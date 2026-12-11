using System.Runtime.InteropServices;

namespace ClassRollCall.App.Native;

/// <summary>
/// 原生窗口消息子类化。
///
/// 为什么需要它：悬浮球使用 WS_EX_NOACTIVATE（点击时不抢 PowerPoint 的键盘焦点），
/// 但 WPF 的鼠标输入分发只在窗口处于激活状态时才处理 WM_LBUTTONDOWN 等消息，
/// 从未激活过的 NOACTIVATE 窗口因此收不到任何点击。
/// 这里直接在 Win32 消息层处理鼠标，既保证"不抢焦点"，又保证点击一定生效。
/// </summary>
internal sealed class WindowSubclass : IDisposable
{
    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    private readonly IntPtr _hwnd;
    private readonly WndProcDelegate _newProc;
    private readonly IntPtr _oldProc;
    private bool _disposed;

    public WindowSubclass(IntPtr hwnd, Func<uint, IntPtr, IntPtr, IntPtr?> handler)
    {
        _hwnd = hwnd;
        _newProc = (hWnd, msg, wParam, lParam) =>
        {
            var result = handler(msg, wParam, lParam);
            if (result.HasValue)
            {
                return result.Value;
            }

            return CallWindowProc(_oldProc, hWnd, msg, wParam, lParam);
        };

        _oldProc = NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWLP_WNDPROC);
        NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWLP_WNDPROC,
            Marshal.GetFunctionPointerForDelegate(_newProc));
    }

    [DllImport("user32.dll", EntryPoint = "CallWindowProcW")]
    private static extern IntPtr CallWindowProc(IntPtr lpPrevWndFunc, IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            if (_oldProc != IntPtr.Zero)
            {
                NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWLP_WNDPROC, _oldProc);
            }
        }
        catch
        {
            // 窗口可能已经销毁。
        }
    }
}
