using System.Windows;
using System.Windows.Interop;

namespace ClassRollCall.App.Native;

/// <summary>显示器信息（物理像素坐标）。</summary>
internal sealed class MonitorInfo
{
    public IntPtr Handle { get; init; }

    public NativeMethods.RECT Monitor { get; init; }

    public NativeMethods.RECT Work { get; init; }

    public bool IsPrimary { get; init; }
}

/// <summary>
/// 窗口层级与窗口样式的核心实现。
///
/// 设计要点（这是整个项目最关键的技术部分）：
/// 1. 两个悬浮窗口都设置为 WS_EX_TOOLWINDOW，不进入任务栏 / Alt+Tab 列表；
/// 2. 使用 SetWindowPos(HWND_TOPMOST) 而不是只依赖 WPF 的 Topmost 属性，
///    并以定时器周期性重申置顶，因为 PowerPoint 放映窗口自身也是 TOPMOST，
///    只有"后来者"才能压在上层，重新激活 PPT 时会把自己提到最前；
/// 3. 悬浮球使用 WS_EX_NOACTIVATE，点击不会抢走 PowerPoint 的键盘焦点；
/// 4. 全部位置计算使用物理像素，配合 PerMonitorV2 DPI，避免不同缩放显示器下错位。
/// </summary>
internal static class WindowLayer
{
    public static IntPtr HandleOf(Window window) => new WindowInteropHelper(window).Handle;

    /// <summary>应用"工具窗口 + 置顶（+ 可选不抢焦点）"扩展样式。</summary>
    public static void ApplyOverlayStyles(Window window, bool noActivate)
    {
        var handle = HandleOf(window);
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var exStyle = NativeMethods.GetWindowLongExStyle(handle);
        exStyle |= NativeMethods.WS_EX_TOOLWINDOW;
        exStyle |= NativeMethods.WS_EX_TOPMOST;
        exStyle &= ~NativeMethods.WS_EX_APPWINDOW;
        if (noActivate)
        {
            exStyle |= NativeMethods.WS_EX_NOACTIVATE;
        }
        else
        {
            exStyle &= ~NativeMethods.WS_EX_NOACTIVATE;
        }

        NativeMethods.SetWindowLongExStyle(handle, exStyle);

        // 关闭 DWM 过渡动画，悬浮窗显示/隐藏更"利落"，也不会出现淡入残影。
        var disable = 1;
        NativeMethods.DwmSetWindowAttribute(handle, NativeMethods.DWMWA_TRANSITIONS_FORCEDISABLED, ref disable,
            sizeof(int));

        NativeMethods.SetWindowPos(
            handle,
            NativeMethods.HWND_TOPMOST,
            0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE |
            NativeMethods.SWP_NOOWNERZORDER | NativeMethods.SWP_FRAMECHANGED);
    }

    /// <summary>重申置顶层级（不激活、不移动、不改变尺寸）。</summary>
    public static void ReassertTopmost(Window window)
    {
        var handle = HandleOf(window);
        if (handle == IntPtr.Zero)
        {
            return;
        }

        NativeMethods.SetWindowPos(
            handle,
            NativeMethods.HWND_TOPMOST,
            0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE |
            NativeMethods.SWP_NOOWNERZORDER);
    }

    public static bool TryGetWindowRect(Window window, out NativeMethods.RECT rect)
    {
        rect = default;
        var handle = HandleOf(window);
        return handle != IntPtr.Zero && NativeMethods.GetWindowRect(handle, out rect);
    }

    /// <summary>按物理像素定位窗口（与 DPI 缩放无关，跨不同缩放的显示器也准确）。</summary>
    public static void MoveTo(Window window, int left, int top)
    {
        var handle = HandleOf(window);
        if (handle == IntPtr.Zero)
        {
            return;
        }

        NativeMethods.SetWindowPos(
            handle,
            NativeMethods.HWND_TOPMOST,
            left, top, 0, 0,
            NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER);
    }

    public static void MoveAndResize(Window window, int left, int top, int width, int height)
    {
        var handle = HandleOf(window);
        if (handle == IntPtr.Zero)
        {
            return;
        }

        NativeMethods.SetWindowPos(
            handle,
            NativeMethods.HWND_TOPMOST,
            left, top, width, height,
            NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER);
    }

    public static NativeMethods.POINT GetCursorPosition()
    {
        NativeMethods.GetCursorPos(out var point);
        return point;
    }

    public static MonitorInfo GetMonitorOfWindow(Window window)
    {
        var handle = HandleOf(window);
        var monitor = handle != IntPtr.Zero
            ? NativeMethods.MonitorFromWindow(handle, NativeMethods.MONITOR_DEFAULTTONEAREST)
            : IntPtr.Zero;

        return Describe(monitor);
    }

    public static MonitorInfo GetMonitorAt(int x, int y)
    {
        var point = new NativeMethods.POINT { X = x, Y = y };
        var monitor = NativeMethods.MonitorFromPoint(point, NativeMethods.MONITOR_DEFAULTTONEAREST);
        return Describe(monitor);
    }

    public static MonitorInfo GetPrimaryMonitor()
    {
        var point = new NativeMethods.POINT { X = 0, Y = 0 };
        var monitor = NativeMethods.MonitorFromPoint(point, NativeMethods.MONITOR_DEFAULTTONEAREST);
        return Describe(monitor);
    }

    public static IReadOnlyList<MonitorInfo> GetAllMonitors()
    {
        var handles = new List<IntPtr>();
        NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMonitor, IntPtr _, ref NativeMethods.RECT _, IntPtr _) =>
        {
            handles.Add(hMonitor);
            return true;
        }, IntPtr.Zero);

        var result = new List<MonitorInfo>();
        foreach (var handle in handles)
        {
            var info = Describe(handle);
            if (info.Monitor.Width > 0 && info.Monitor.Height > 0)
            {
                result.Add(info);
            }
        }

        if (result.Count == 0)
        {
            result.Add(GetPrimaryMonitor());
        }

        return result;
    }

    /// <summary>把矩形限制在显示器工作区内（尺寸过大时先压缩尺寸）。</summary>
    public static (int Left, int Top, int Width, int Height) FitToMonitor(
        MonitorInfo monitor, int left, int top, int width, int height, int margin = 0)
    {
        var work = monitor.Work;
        width = Math.Min(width, Math.Max(120, work.Width - margin * 2));
        height = Math.Min(height, Math.Max(120, work.Height - margin * 2));

        var minLeft = work.Left + margin;
        var minTop = work.Top + margin;
        var maxLeft = work.Right - width - margin;
        var maxTop = work.Bottom - height - margin;

        left = maxLeft < minLeft ? minLeft : Math.Clamp(left, minLeft, maxLeft);
        top = maxTop < minTop ? minTop : Math.Clamp(top, minTop, maxTop);
        return (left, top, width, height);
    }

    private static MonitorInfo Describe(IntPtr monitor)
    {
        var info = new NativeMethods.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (monitor == IntPtr.Zero || !NativeMethods.GetMonitorInfo(monitor, ref info))
        {
            // 极罕见的失败情况：退化为主显示屏的通常尺寸，保证程序仍可用。
            var fallback = new NativeMethods.RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };
            var work = new NativeMethods.RECT { Left = 0, Top = 0, Right = 1920, Bottom = 1040 };
            return new MonitorInfo { Handle = IntPtr.Zero, Monitor = fallback, Work = work, IsPrimary = true };
        }

        return new MonitorInfo
        {
            Handle = monitor,
            Monitor = info.rcMonitor,
            Work = info.rcWork,
            IsPrimary = (info.dwFlags & 1) == 1,
        };
    }
}
