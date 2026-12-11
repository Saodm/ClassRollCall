using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ClassRollCall.App.Native;
using ClassRollCall.App.Services;
using ClassRollCall.Core;

namespace ClassRollCall.App.Views;

/// <summary>
/// 悬浮球窗口：无边框、置顶、工具窗口（不进任务栏 / Alt+Tab）、不抢键盘焦点。
/// 单击开合点名面板，拖动改变位置，右键弹出功能菜单。
///
/// 鼠标消息全部在 Win32 层（子类化 WndProc）处理。原因见 Native\WindowSubclass.cs：
/// WS_EX_NOACTIVATE 窗口从未被激活时，WPF 的鼠标输入管线不会投递点击事件，
/// 只有直接处理窗口消息才能同时做到"不抢焦点"和"点击有效"。
/// </summary>
public partial class BallWindow : Window
{
    private const int DragThreshold = 3;

    private readonly AppHost _host;
    private WindowSubclass? _subclass;
    private NativeMethods.POINT _downScreenPoint;
    private bool _dragging;
    private bool _leftDown;

    public BallWindow(AppHost host)
    {
        _host = host;
        InitializeComponent();
    }

    /// <summary>单击悬浮球（用于开合点名面板）。</summary>
    public event EventHandler? Clicked;

    /// <summary>右键悬浮球（用于弹出功能菜单）。</summary>
    public event EventHandler? MenuRequested;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // NOACTIVATE：点击悬浮球不会把键盘焦点从 PowerPoint 抢走，PPT 仍可用键盘翻页。
        WindowLayer.ApplyOverlayStyles(this, noActivate: true);
        ApplyAppearance();

        var handle = WindowLayer.HandleOf(this);
        if (handle != IntPtr.Zero)
        {
            _subclass = new WindowSubclass(handle, HandleWindowMessage);
        }
    }

    /// <summary>尺寸 / 不透明度 / 圆角实时生效。</summary>
    public void ApplyAppearance()
    {
        var settings = _host.Settings;
        var size = Math.Clamp(settings.BallSize, AppSettings.MinBallSize, AppSettings.MaxBallSize);

        Width = size;
        Height = size;
        RootGrid.Width = size;
        RootGrid.Height = size;

        var radius = size / 2.0 * (Math.Clamp(settings.BallCornerRadius, 0, 100) / 100.0);
        BallBorder.CornerRadius = new CornerRadius(radius);

        BallGlyph.FontSize = Math.Max(11, size * 0.44);

        // 不透明度：70 = 70% 不透明（默认），数值越小越通透。
        BallBorder.Opacity = Math.Clamp(settings.BallOpacity / 100.0, 0.2, 1.0);

        WindowLayer.ReassertTopmost(this);
    }

    /// <summary>默认位置：主显示器工作区右侧中间。</summary>
    public void PositionToDefault()
    {
        var monitor = WindowLayer.GetPrimaryMonitor();
        var physical = GetPhysicalSize();
        const int margin = 10;
        var left = monitor.Work.Right - physical.Width - margin;
        var top = monitor.Work.Top + (monitor.Work.Height - physical.Height) / 2;
        WindowLayer.MoveTo(this, left, top);
    }

    /// <summary>恢复上次位置；若位置已失效（显示器被移除等）则回到默认位置。</summary>
    public void RestorePosition()
    {
        var settings = _host.Settings;
        if (double.IsNaN(settings.BallLeft) || double.IsNaN(settings.BallTop))
        {
            PositionToDefault();
            return;
        }

        var physical = GetPhysicalSize();
        var left = (int)Math.Round(settings.BallLeft);
        var top = (int)Math.Round(settings.BallTop);
        var monitor = WindowLayer.GetMonitorAt(left + physical.Width / 2, top + physical.Height / 2);
        var fitted = WindowLayer.FitToMonitor(monitor, left, top, physical.Width, physical.Height, margin: 2);
        WindowLayer.MoveTo(this, fitted.Left, fitted.Top);
    }

    public void SavePosition()
    {
        if (WindowLayer.TryGetWindowRect(this, out var rect))
        {
            _host.Settings.BallLeft = rect.Left;
            _host.Settings.BallTop = rect.Top;
            _host.SaveSettings();
        }
    }

    internal NativeMethods.RECT GetPhysicalRect() =>
        WindowLayer.TryGetWindowRect(this, out var rect)
            ? rect
            : new NativeMethods.RECT
            {
                Left = (int)Left,
                Top = (int)Top,
                Right = (int)(Left + Width),
                Bottom = (int)(Top + Height),
            };

    private (int Width, int Height) GetPhysicalSize()
    {
        var rect = GetPhysicalRect();
        return (Math.Max(1, rect.Width), Math.Max(1, rect.Height));
    }

    // ================= Win32 鼠标处理 =================

    private IntPtr? HandleWindowMessage(uint msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case NativeMethods.WM_NCHITTEST:
                // 圆角以外的透明角落不接收点击，直接穿透给下面的 PPT / 桌面，
                // 保证悬浮球"看起来占多大，就遮挡多大"。
                var x = (short)(lParam.ToInt64() & 0xFFFF);
                var y = (short)((lParam.ToInt64() >> 16) & 0xFFFF);
                return IsInsideShape(x, y) ? NativeMethods.HTCLIENT : NativeMethods.HTTRANSPARENT;

            case NativeMethods.WM_LBUTTONDOWN:
                _leftDown = true;
                _dragging = false;
                _downScreenPoint = WindowLayer.GetCursorPosition();
                // 鼠标捕获交给系统，拖动时即使指针离开悬浮球也能持续收到消息。
                NativeMethods.SetCapture(WindowLayer.HandleOf(this));
                return IntPtr.Zero;

            case NativeMethods.WM_MOUSEMOVE:
                if (_leftDown)
                {
                    DragToCursor();
                    return IntPtr.Zero;
                }

                return null;

            case NativeMethods.WM_LBUTTONUP:
                if (!_leftDown)
                {
                    return null;
                }

                _leftDown = false;
                NativeMethods.ReleaseCapture();

                if (_dragging)
                {
                    _dragging = false;
                    SavePosition();
                }
                else
                {
                    Clicked?.Invoke(this, EventArgs.Empty);
                }

                return IntPtr.Zero;

            case NativeMethods.WM_RBUTTONUP:
            case NativeMethods.WM_CONTEXTMENU:
                MenuRequested?.Invoke(this, EventArgs.Empty);
                return IntPtr.Zero;

            case NativeMethods.WM_MOUSEWHEEL:
                HandleWheel(wParam);
                return IntPtr.Zero;

            default:
                return null;
        }
    }

    /// <summary>屏幕坐标是否落在悬浮球实际绘制的圆角形状内（圆角外的透明角落点击穿透）。</summary>
    private bool IsInsideShape(int screenX, int screenY)
    {
        var rect = GetPhysicalRect();
        var localX = screenX - rect.Left;
        var localY = screenY - rect.Top;
        var width = Math.Max(1, rect.Width);
        var height = Math.Max(1, rect.Height);

        var radius = Math.Min(width, height) / 2.0 *
                     (Math.Clamp(_host.Settings.BallCornerRadius, 0, 100) / 100.0);
        if (radius <= 0.5)
        {
            return true;
        }

        double centerX, centerY;
        if (localX < radius && localY < radius)
        {
            centerX = radius;
            centerY = radius;
        }
        else if (localX > width - radius && localY < radius)
        {
            centerX = width - radius;
            centerY = radius;
        }
        else if (localX < radius && localY > height - radius)
        {
            centerX = radius;
            centerY = height - radius;
        }
        else if (localX > width - radius && localY > height - radius)
        {
            centerX = width - radius;
            centerY = height - radius;
        }
        else
        {
            return true;
        }

        var dx = localX - centerX;
        var dy = localY - centerY;
        return dx * dx + dy * dy <= radius * radius;
    }

    private void DragToCursor()
    {
        var cursor = WindowLayer.GetCursorPosition();
        var dx = cursor.X - _downScreenPoint.X;
        var dy = cursor.Y - _downScreenPoint.Y;
        if (!_dragging && (Math.Abs(dx) > DragThreshold || Math.Abs(dy) > DragThreshold))
        {
            _dragging = true;
        }

        if (!_dragging)
        {
            return;
        }

        var physical = GetPhysicalSize();
        var target = WindowLayer.FitToMonitor(
            WindowLayer.GetMonitorAt(cursor.X, cursor.Y),
            cursor.X - physical.Width / 2,
            cursor.Y - physical.Height / 2,
            physical.Width,
            physical.Height,
            margin: 2);
        WindowLayer.MoveTo(this, target.Left, target.Top);

        // 拖动过程中同步记录，异常退出也不会丢失位置。
        _host.Settings.BallLeft = target.Left;
        _host.Settings.BallTop = target.Top;
    }

    private void HandleWheel(IntPtr wParam)
    {
        // Ctrl + 滚轮：快速调节悬浮球大小（设置界面里也能精确调）。
        var keys = (wParam.ToInt64() >> 16) & 0xFFFF;
        if ((keys & NativeMethods.MK_CONTROL) == 0)
        {
            return;
        }

        var delta = NativeMethods.GetWheelDelta(wParam);
        var step = delta > 0 ? 4 : -4;
        _host.Settings.BallSize = Math.Clamp(
            _host.Settings.BallSize + step, AppSettings.MinBallSize, AppSettings.MaxBallSize);
        ApplyAppearance();
        SavePosition();
        _host.SaveSettings();
    }

    protected override void OnClosed(EventArgs e)
    {
        _subclass?.Dispose();
        _subclass = null;
        base.OnClosed(e);
    }
}
