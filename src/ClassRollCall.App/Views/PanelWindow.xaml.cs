using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ClassRollCall.App.Native;
using ClassRollCall.App.Services;
using ClassRollCall.Core;

namespace ClassRollCall.App.Views;

/// <summary>
/// 点名面板：独立小窗口，置顶但不抢焦点（避免打断 PPT 放映的键盘操作）。
/// 默认贴着悬浮球显示在屏幕右侧，绝不遮挡悬浮球。
/// </summary>
public partial class PanelWindow : Window
{
    private readonly AppHost _host;
    private readonly Random _rollRandom = new();

    private bool _rolling;
    private bool _suppressClassChanged;
    private bool _doubleMode;

    // 标题栏拖动
    private bool _headerDragging;
    private Point _headerDownScreenPoint;
    private NativeMethods.POINT _headerDownOrigin;
    private NativeMethods.RECT _headerDownRect;

    // 点击面板外部即关闭（低层鼠标钩子，只在面板可见时安装）
    private LowLevelMouseHook? _outsideClickHook;
    private Func<NativeMethods.POINT, bool>? _outsideExempt;

    public PanelWindow(AppHost host)
    {
        _host = host;
        InitializeComponent();
        _host.ClassesChanged += OnClassesChanged;
        UpdateLayout();
    }

    /// <summary>用户点 × 或按 Esc 关闭面板时触发（不退出程序）。</summary>
    public event EventHandler? CloseRequested;

    /// <summary>需要打开人员管理窗口（名单为空时给出快捷入口）。</summary>
    public event EventHandler? ManageRequested;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // 面板需要响应鼠标控件，但仍不激活窗口，避免 PPT 失去键盘焦点。
        // 注意：这里只加 TOOLWINDOW + TOPMOST，不加 NOACTIVATE —— WPF 的按钮点击需要窗口可接收鼠标消息，
        // 而 NOACTIVATE 的窗口在部分场景下点击不会切换到输入状态。悬浮球才使用 NOACTIVATE。
        WindowLayer.ApplyOverlayStyles(this, noActivate: false);
        ApplySize();
    }

    /// <summary>
    /// 面板显示时开始监听"点击面板外部"，隐藏时停止。
    /// 用低层鼠标钩子，因为面板刻意不抢焦点，失焦事件并不可靠。
    /// </summary>
    /// <param name="exempt">判断某点是否属于"豁免区域"（通常是悬浮球），落在这里不算外部点击。</param>
    internal void SetOutsideClickCloseEnabled(bool enabled, Func<NativeMethods.POINT, bool>? exempt = null)
    {
        _outsideExempt = exempt;
        if (enabled)
        {
            if (_outsideClickHook is { IsInstalled: true })
            {
                return;
            }

            _outsideClickHook?.Dispose();
            _outsideClickHook = new LowLevelMouseHook(IsOutsidePanel, () =>
            {
                // 钩子回调运行在系统钩子线程，必须切回 UI 线程再操作窗口。
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (IsVisible && !_headerDragging)
                    {
                        CloseRequested?.Invoke(this, EventArgs.Empty);
                    }
                }));
            });

            if (!_outsideClickHook.IsInstalled)
            {
                AppLog.Warn("面板外部点击关闭：鼠标钩子安装失败，该功能不可用。");
            }
        }
        else
        {
            _outsideClickHook?.Dispose();
            _outsideClickHook = null;
            _outsideExempt = null;
        }
    }

    /// <summary>给定屏幕坐标是否落在面板外（悬浮球所在区域视为内部，交给悬浮球自己处理开合）。</summary>
    private bool IsOutsidePanel(NativeMethods.POINT point)
    {
        if (!WindowLayer.TryGetWindowRect(this, out var rect))
        {
            return false;
        }

        var insidePanel = point.X >= rect.Left && point.X <= rect.Right &&
                          point.Y >= rect.Top && point.Y <= rect.Bottom;
        if (insidePanel)
        {
            return false;
        }

        // 悬浮球本身不当作"外部"：否则"点悬浮球关面板"会先被这里关掉，
        // 紧接着悬浮球的单击逻辑又把它打开，出现闪烁。
        return _outsideExempt?.Invoke(point) != true;
    }

    protected override void OnClosed(EventArgs e)
    {
        _outsideClickHook?.Dispose();
        _outsideClickHook = null;
        _host.ClassesChanged -= OnClassesChanged;
        base.OnClosed(e);
    }

    public bool IsAnimating => _rolling;

    /// <summary>面板尺寸实时生效。</summary>
    public void ApplySize()
    {
        var settings = _host.Settings;
        var scale = GetDpi() / 96.0;
        var width = Math.Clamp(settings.PanelWidth, AppSettings.MinPanelWidth, AppSettings.MaxPanelWidth);
        var height = Math.Clamp(settings.PanelHeight, AppSettings.MinPanelHeight, AppSettings.MaxPanelHeight);

        Width = width;
        Height = height;

        // 用物理像素精确设置窗口大小，避免 DPI 缩放带来的边界误差。
        var rect = GetPhysicalRect();
        if (rect.Width > 0)
        {
            WindowLayer.MoveAndResize(this, rect.Left, rect.Top, (int)Math.Round(width * scale), (int)Math.Round(height * scale));
        }

        LayoutNames();
        WindowLayer.ReassertTopmost(this);
    }

    public void RefreshClassList()
    {
        _suppressClassChanged = true;
        try
        {
            var classes = _host.Classes.GetAll();
            var currentId = _host.CurrentClassId;

            ClassCombo.Items.Clear();
            foreach (var cls in classes)
            {
                ClassCombo.Items.Add(new ComboBoxItem { Content = cls.DisplayName, Tag = cls.Id });
            }

            ClassCombo.IsEnabled = classes.Count > 0;

            var selectedIndex = -1;
            for (var i = 0; i < ClassCombo.Items.Count; i++)
            {
                if (ClassCombo.Items[i] is ComboBoxItem item && item.Tag is long id && id == currentId)
                {
                    selectedIndex = i;
                    break;
                }
            }

            ClassCombo.SelectedIndex = selectedIndex;
        }
        finally
        {
            _suppressClassChanged = false;
        }

        RefreshIdleState();
    }

    /// <summary>面板刚显示时展示当前状态提示（无名单 / 人数不足等）。</summary>
    public void RefreshIdleState()
    {
        if (_rolling)
        {
            return;
        }

        var students = _host.CurrentStudents();
        if (students.Count == 0)
        {
            ShowStatus("当前班级还没有学生\n请右键悬浮球 → 人员管理 导入名单", isError: true);
            DrawOneButton.IsEnabled = false;
            DrawTwoButton.IsEnabled = false;
        }
        else if (students.Count < 2)
        {
            ShowStatus($"{students[0].Name}\n（班级只有 1 人，抽两人不可用）", isError: false);
            DrawOneButton.IsEnabled = true;
            DrawTwoButton.IsEnabled = false;
            DrawTwoButton.ToolTip = "当前班级不足 2 人，无法抽两人";
        }
        else
        {
            ShowReadyState();
            DrawOneButton.IsEnabled = true;
            DrawTwoButton.IsEnabled = true;
            DrawTwoButton.ToolTip = "随机抽取两名不同学生";
        }
    }

    private void ShowReadyState()
    {
        StatusText.Visibility = Visibility.Collapsed;
        SingleNameHost.Visibility = Visibility.Visible;
        DoubleNameHost.Visibility = Visibility.Collapsed;
        _doubleMode = false;
        NameText.Text = "准备就绪";
        NameText.Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x9B, 0xB5));
        NameText.FontWeight = FontWeights.Normal;
        LayoutNames();
    }

    private void ShowStatus(string message, bool isError)
    {
        StatusText.Text = message;
        StatusText.Foreground = isError ? Theme.AccentError : Theme.AccentWarn;
        StatusText.Visibility = Visibility.Visible;
        SingleNameHost.Visibility = Visibility.Collapsed;
        DoubleNameHost.Visibility = Visibility.Collapsed;
    }

    private void ShowSingleName(string name)
    {
        StatusText.Visibility = Visibility.Collapsed;
        SingleNameHost.Visibility = Visibility.Visible;
        DoubleNameHost.Visibility = Visibility.Collapsed;
        _doubleMode = false;

        NameText.Text = name;
        NameText.Foreground = Theme.NameBrush;
        NameText.FontWeight = FontWeights.Bold;
        LayoutNames();
    }

    private void ShowDoubleNames(string first, string second)
    {
        StatusText.Visibility = Visibility.Collapsed;
        SingleNameHost.Visibility = Visibility.Collapsed;
        DoubleNameHost.Visibility = Visibility.Visible;
        _doubleMode = true;

        NameTextA.Text = first;
        NameTextB.Text = second;
        NameTextA.FontWeight = FontWeights.Bold;
        NameTextB.FontWeight = FontWeights.Bold;
        NameTextA.Foreground = Theme.NameBrush;
        NameTextB.Foreground = Theme.NameBrush;
        LayoutNames();
    }

    /// <summary>
    /// 姓名是面板里最重要的内容：字号按面板实际尺寸自动计算，
    /// 并随字数（2~4 字人名、少数英文名）自动缩小，保证不挤成一团也不会溢出边框。
    /// </summary>
    private void LayoutNames()
    {
        var settings = _host.Settings;
        var innerWidth = Math.Max(80, NameBox.ActualWidth - 28);
        var innerHeight = Math.Max(40, NameBox.ActualHeight - 12);

        var manual = settings.NameFontSize;
        if (_doubleMode)
        {
            var available = Math.Max(24, (innerHeight - 18) / 2.0);
            var basis = manual > 0 ? manual : Math.Min(innerWidth * 0.40, available * 0.95);
            var sizeA = FitFont(NameTextA.Text, basis, innerWidth, available);
            var sizeB = FitFont(NameTextB.Text, basis, innerWidth, available);
            var size = Math.Min(sizeA, sizeB);
            NameTextA.FontSize = size;
            NameTextB.FontSize = size;
        }
        else
        {
            var basis = manual > 0 ? manual : Math.Min(innerWidth * 0.85, innerHeight);
            NameText.FontSize = FitFont(NameText.Text, basis, innerWidth, innerHeight);
        }
    }

    /// <summary>汉字近似 1em 宽、行高约 1.35em，据此把字号压进可用区域内。</summary>
    private static double FitFont(string? text, double basis, double maxWidth, double maxHeight)
    {
        const double LineHeightFactor = 1.36;
        var length = Math.Max(1, string.IsNullOrEmpty(text) ? 2 : text.Length);

        var size = Math.Max(18, basis);
        size = Math.Min(size, maxWidth / length);
        size = Math.Min(size, maxHeight / LineHeightFactor);
        return Math.Clamp(size, 14, 200);
    }

    // ================= 抽取 =================

    private void OnDrawOne(object sender, RoutedEventArgs e) => _ = DrawAsync(1);

    private void OnDrawTwo(object sender, RoutedEventArgs e) => _ = DrawAsync(2);

    private async Task DrawAsync(int count)
    {
        if (_rolling)
        {
            return;
        }

        var classId = _host.CurrentClassId;
        if (classId == 0)
        {
            ShowStatus("还没有班级，请先在人员管理中新建班级", isError: true);
            return;
        }

        var pool = _host.CurrentStudents();
        if (pool.Count == 0)
        {
            ShowStatus("当前班级没有学生\n请右键悬浮球 → 人员管理 导入名单", isError: true);
            return;
        }

        if (count == 2 && pool.Count < 2)
        {
            ShowStatus("当前班级不足 2 人，无法抽两人", isError: true);
            return;
        }

        _rolling = true;
        DrawOneButton.IsEnabled = false;
        DrawTwoButton.IsEnabled = false;
        StatusText.Visibility = Visibility.Collapsed;

        try
        {
            var animate = _host.Settings.AnimationEnabled;
            if (animate)
            {
                // 短促的滚动动画（约 600ms），不影响课堂节奏。
                var duration = count == 2 ? 620 : 520;
                var start = DateTime.UtcNow;
                var interval = 34;
                while ((DateTime.UtcNow - start).TotalMilliseconds < duration)
                {
                    if (count == 1)
                    {
                        ShowSingleName(pool[_rollRandom.Next(pool.Count)].Name);
                    }
                    else
                    {
                        var a = pool[_rollRandom.Next(pool.Count)].Name;
                        var b = pool[_rollRandom.Next(pool.Count)].Name;
                        if (a == b && pool.Count > 1)
                        {
                            b = pool[(_rollRandom.Next(pool.Count) + 1) % pool.Count].Name;
                        }

                        ShowDoubleNames(a, b);
                    }

                    await Task.Delay(interval);
                }
            }

            // 每个学生概率均等，抽两人时不会重复。
            var picked = _host.Draw.Pick(pool, count);
            if (picked.Count == 0)
            {
                RefreshIdleState();
                return;
            }

            if (picked.Count == 1)
            {
                ShowSingleName(picked[0].Name);
            }
            else
            {
                ShowDoubleNames(picked[0].Name, picked[1].Name);
            }

            PlayRevealAnimation();

            try
            {
                _host.History.Record(classId, picked);
            }
            catch (Exception ex)
            {
                AppLog.Warn("写入抽取记录失败：" + ex.Message);
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("抽取失败。", ex);
            ShowStatus("抽取时出现异常：" + ex.Message, isError: true);
        }
        finally
        {
            _rolling = false;
            var students = _host.CurrentStudents();
            DrawOneButton.IsEnabled = students.Count > 0;
            DrawTwoButton.IsEnabled = students.Count >= 2;
        }
    }

    private void PlayRevealAnimation()
    {
        var host = _doubleMode ? (UIElement)DoubleNameHost : SingleNameHost;
        var transform = new ScaleTransform(0.86, 0.86);
        host.RenderTransform = transform;
        host.RenderTransformOrigin = new Point(0.5, 0.5);
        host.Opacity = 0.2;

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var duration = TimeSpan.FromMilliseconds(260);
        transform.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.86, 1.0, duration) { EasingFunction = ease });
        transform.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.86, 1.0, duration) { EasingFunction = ease });
        host.BeginAnimation(OpacityProperty, new DoubleAnimation(0.2, 1.0, TimeSpan.FromMilliseconds(180)));
    }

    // ================= 班级切换 =================

    private void OnClassChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressClassChanged)
        {
            return;
        }

        if (ClassCombo.SelectedItem is ComboBoxItem item && item.Tag is long id && id != _host.CurrentClassId)
        {
            _host.CurrentClassId = id;
            RefreshIdleState();
        }
    }

    private void OnClassesChanged(object? sender, EventArgs e)
    {
        if (!IsVisible)
        {
            return;
        }

        Dispatcher.BeginInvoke(new Action(() =>
        {
            RefreshClassList();
            RefreshIdleState();
        }));
    }

    // ================= 定位 =================

    /// <summary>
    /// 定位在悬浮球旁边：优先显示在屏幕内侧（左侧），
    /// 始终与悬浮球保持不重叠，并自动收进显示器工作区。
    /// </summary>
    public void PositionBesideBall(BallWindow ball)
    {
        var settings = _host.Settings;
        var scale = GetDpi() / 96.0;
        var width = (int)Math.Round(settings.PanelWidth * scale);
        var height = (int)Math.Round(settings.PanelHeight * scale);

        var ballRect = ball.GetPhysicalRect();
        var monitor = WindowLayer.GetMonitorAt(
            ballRect.Left + ballRect.Width / 2,
            ballRect.Top + ballRect.Height / 2);

        int left, top;

        if (!double.IsNaN(settings.PanelLeft) && !double.IsNaN(settings.PanelTop))
        {
            left = (int)Math.Round(settings.PanelLeft);
            top = (int)Math.Round(settings.PanelTop);
        }
        else
        {
            const int gap = 10;
            var ballOnRightHalf = ballRect.Left + ballRect.Width / 2 >= monitor.Work.Left + monitor.Work.Width / 2;
            left = ballOnRightHalf
                ? ballRect.Right - width - gap * scale > monitor.Work.Left + gap
                    ? ballRect.Left - width - (int)(gap * scale)
                    : monitor.Work.Left + (int)(gap * scale)
                : ballRect.Right + (int)(gap * scale);

            // 面板与悬浮球垂直居中对齐，但不超出工作区。
            top = ballRect.Top + ballRect.Height / 2 - height / 2;
            top = WindowLayer.FitToMonitor(monitor, left, top, width, height, margin: 8).Top;
        }

        var fitted = WindowLayer.FitToMonitor(monitor, left, top, width, height, margin: 8);

        // 若与悬浮球重叠（例如面板被拖到球的位置），优先把面板挪开。
        fitted = AvoidOverlap(fitted, ballRect, monitor, scale);

        WindowLayer.MoveAndResize(this, fitted.Left, fitted.Top, fitted.Width, fitted.Height);
    }

    private (int Left, int Top, int Width, int Height) AvoidOverlap(
        (int Left, int Top, int Width, int Height) panel, NativeMethods.RECT ball, MonitorInfo monitor, double scale)
    {
        var overlaps = panel.Left < ball.Right && panel.Left + panel.Width > ball.Left &&
                       panel.Top < ball.Bottom && panel.Top + panel.Height > ball.Top;
        if (!overlaps)
        {
            return panel;
        }

        var leftCandidate = ball.Left - panel.Width - (int)(10 * scale);
        if (leftCandidate >= monitor.Work.Left + 8)
        {
            return (leftCandidate, panel.Top, panel.Width, panel.Height);
        }

        var rightCandidate = ball.Right + (int)(10 * scale);
        if (rightCandidate + panel.Width <= monitor.Work.Right - 8)
        {
            return (rightCandidate, panel.Top, panel.Width, panel.Height);
        }

        var upCandidate = ball.Top - panel.Height - (int)(10 * scale);
        if (upCandidate >= monitor.Work.Top + 8)
        {
            return (panel.Left, upCandidate, panel.Width, panel.Height);
        }

        var downCandidate = ball.Bottom + (int)(10 * scale);
        return (panel.Left, downCandidate, panel.Width, panel.Height);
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

    public double GetDpi()
    {
        var handle = WindowLayer.HandleOf(this);
        var dpi = handle == IntPtr.Zero ? 0 : NativeMethods.GetDpiForWindow(handle);
        return dpi == 0 ? 96 : dpi;
    }

    private void SavePanelPosition()
    {
        if (WindowLayer.TryGetWindowRect(this, out var rect))
        {
            _host.Settings.PanelLeft = rect.Left;
            _host.Settings.PanelTop = rect.Top;
            _host.SaveSettings();
        }
    }

    // ================= 拖动与关闭 =================

    private void OnHeaderMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is ComboBox or ComboBoxItem)
        {
            return;
        }

        if (e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        _headerDragging = true;
        NativeMethods.GetCursorPos(out _headerDownOrigin);
        _headerDownScreenPoint = PointToScreen(e.GetPosition(this));
        _headerDownRect = GetPhysicalRect();

        // 显式在原生层也捕获一次鼠标：WPF 的 CaptureMouse 在某些情况下
        // （例如拖动过程中窗口被 SetWindowPos 移动）会丢失捕获，
        // 而这里必须保证 MouseUp 一定能收到，否则会残留"拖动中"状态，
        // 导致之后按钮点不动 —— 这正是之前那个 bug 的成因。
        NativeMethods.SetCapture(WindowLayer.HandleOf(this));

        var element = (UIElement)sender;
        element.CaptureMouse();

        e.Handled = false;
    }

    private void OnHeaderMouseMove(object sender, MouseEventArgs e)
    {
        if (!_headerDragging)
        {
            return;
        }

        if (e.LeftButton != MouseButtonState.Pressed)
        {
            // 鼠标键已在别处松开（没收到的 MouseUp）：立刻结束拖动，防止状态卡死。
            EndHeaderDrag(save: true);
            return;
        }

        NativeMethods.GetCursorPos(out var cursor);

        // 用物理像素直接算位移，避免 DIP/物理像素混算导致的跳动。
        var dx = cursor.X - _headerDownOrigin.X;
        var dy = cursor.Y - _headerDownOrigin.Y;

        var target = WindowLayer.FitToMonitor(
            WindowLayer.GetMonitorAt(cursor.X, cursor.Y),
            _headerDownRect.Left + dx,
            _headerDownRect.Top + dy,
            _headerDownRect.Width,
            _headerDownRect.Height,
            margin: 0);
        WindowLayer.MoveTo(this, target.Left, target.Top);
    }

    private void OnHeaderMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_headerDragging)
        {
            return;
        }

        EndHeaderDrag(save: true);
        e.Handled = true;
    }

    /// <summary>结束拖动并释放所有鼠标捕获（原生 + WPF）。</summary>
    private void EndHeaderDrag(bool save)
    {
        if (!_headerDragging)
        {
            return;
        }

        _headerDragging = false;

        if (Mouse.Captured is UIElement captured)
        {
            captured.ReleaseMouseCapture();
        }

        Mouse.Capture(null);
        NativeMethods.ReleaseCapture();

        if (save)
        {
            SavePanelPosition();
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>名单为空时，点击提示文字直接打开人员管理。</summary>
    private void OnStatusClick(object sender, MouseButtonEventArgs e)
    {
        ManageRequested?.Invoke(this, EventArgs.Empty);
        e.Handled = true;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            CloseRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        base.OnPreviewKeyDown(e);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        LayoutNames();
    }
}
