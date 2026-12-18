using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ClassRollCall.App.Native;
using ClassRollCall.App.Views;
using ClassRollCall.Core;
using Forms = System.Windows.Forms;

namespace ClassRollCall.App.Services;

/// <summary>
/// 窗口管理器：负责悬浮球 / 点名面板 / 功能窗口的创建、定位、显示与置顶维持。
/// 只有悬浮球是"常驻窗口"，其它窗口关闭后只是隐藏，程序继续常驻后台。
/// </summary>
public sealed class WindowManager : IDisposable
{
    private readonly BallWindow _ball;
    private System.Windows.Threading.DispatcherTimer? _topmostTimer;
    private bool _exiting;

    public WindowManager(AppHost host)
    {
        Host = host;
        Ball = new BallWindow(host);
        Panel = new PanelWindow(host);
        Tray = new TrayIconService(this);

        _ball = Ball;
        _ball.Clicked += (_, _) => TogglePanel();
        _ball.MenuRequested += (_, _) => ShowBallContextMenu();

        Panel.CloseRequested += (_, _) => HidePanel();
        Panel.ManageRequested += (_, _) => OpenManageWindow();

        Host.SettingsChanged += (_, _) => OnSettingsChanged();
        Host.ClassesChanged += (_, _) => Panel.RefreshIdleState();
    }

    public AppHost Host { get; }

    public BallWindow Ball { get; }

    public PanelWindow Panel { get; }

    public TrayIconService Tray { get; }

    public ManageWindow? ManageWindow { get; private set; }

    public SettingsWindow? SettingsWindow { get; private set; }

    public bool IsPanelVisible => Panel.IsVisible;

    /// <summary>启动流程：显示悬浮球（背景常驻），按设置决定是否启用托盘。</summary>
    public void Start()
    {
        Ball.RestorePosition();
        Ball.Show();
        Ball.ApplyAppearance();
        Ball.RestorePosition();

        // 托盘图标依赖 NotifyIcon / 资源管理器外壳，在受限环境（安全软件拦截、
        // shell 未就绪）里可能失败。托盘失败不能让悬浮球也起不来，这里单独兜住。
        try
        {
            Tray.SetVisible(Host.Settings.ShowTrayIcon);
            Tray.RefreshMenuState();
        }
        catch (Exception ex)
        {
            AppLog.Warn("托盘图标启用失败（不影响悬浮球）：" + ex.Message);
        }

        StartTopmostTimer();

        try
        {
            Panel.RefreshClassList();
        }
        catch (Exception ex)
        {
            AppLog.Warn("预加载班级列表失败（面板打开时会重试）：" + ex.Message);
        }

        AppLog.Info("悬浮球已显示，应用进入后台常驻。");

        if (!Host.Settings.ShowTrayIcon)
        {
            // 关闭托盘后仍要能用：仅提示一次不影响课堂。
            AppLog.Info("托盘图标已关闭（可在设置中重新打开）。");
        }
    }

    /// <summary>周期性重申置顶，才能持续压住 PPT 放映等同样声明 TOPMOST 的窗口。</summary>
    private void StartTopmostTimer()
    {
        _topmostTimer?.Stop();
        _topmostTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(900),
        };
        _topmostTimer.Tick += (_, _) =>
        {
            if (!Host.Settings.TopmostKeepAlive)
            {
                return;
            }

            if (Ball.IsVisible)
            {
                WindowLayer.ReassertTopmost(Ball);
            }

            if (Panel.IsVisible)
            {
                WindowLayer.ReassertTopmost(Panel);
            }
        };
        _topmostTimer.Start();
    }

    public void TogglePanel()
    {
        if (Panel.IsVisible)
        {
            HidePanel();
        }
        else
        {
            ShowPanel();
        }

        Tray.RefreshMenuState();
    }

    public void ShowPanel()
    {
        Panel.RefreshClassList();
        Panel.RefreshIdleState();
        Panel.ApplySize();
        Panel.Show();
        Panel.PositionBesideBall(Ball);
        Panel.RefreshIdleState();
        WindowLayer.ReassertTopmost(Panel);
        Panel.SetOutsideClickCloseEnabled(true, IsPointOnBall);
        Tray.RefreshMenuState();
    }

    /// <summary>该屏幕点是否落在悬浮球窗口内（点悬浮球开关面板时不触发"点外面关闭"）。</summary>
    private bool IsPointOnBall(NativeMethods.POINT point)
    {
        if (!Ball.IsVisible || !WindowLayer.TryGetWindowRect(Ball, out var rect))
        {
            return false;
        }

        return point.X >= rect.Left && point.X <= rect.Right &&
               point.Y >= rect.Top && point.Y <= rect.Bottom;
    }

    public void HidePanel()
    {
        if (!Panel.IsVisible)
        {
            return;
        }

        Panel.SetOutsideClickCloseEnabled(false);
        Panel.Hide();
        Tray.RefreshMenuState();
    }

    public void ShowBall()
    {
        if (!Ball.IsVisible)
        {
            Ball.Show();
        }

        Ball.ApplyAppearance();
        WindowLayer.ReassertTopmost(Ball);
    }

    public void SetAutoStart(bool enabled)
    {
        var previous = Host.Settings.AutoStart;
        if (!Host.AutoStart.SetEnabled(enabled, out var error))
        {
            Host.Settings.AutoStart = previous;
            Host.SaveSettings();
            MessageBox.Show(error ?? "设置开机自启动失败。", "课堂悬浮点名器",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            Tray.RefreshMenuState();
            return;
        }

        Host.Settings.AutoStart = enabled;
        Host.SaveSettings();
        Tray.RefreshMenuState();

        if (SettingsWindow is { IsLoaded: true } settingsWindow)
        {
            settingsWindow.RefreshAutoStartState();
        }
    }

    public bool IsAutoStartRegistered() => Host.AutoStart.GetState().Enabled;

    public void OpenManageWindow()
    {
        if (ManageWindow is { IsLoaded: true } existing)
        {
            existing.Activate();
            existing.Focus();
            return;
        }

        var window = new ManageWindow(Host) { Owner = null };
        window.Closed += (_, _) => ManageWindow = null;
        ManageWindow = window;
        window.Show();
        window.Activate();
    }

    public void OpenSettingsWindow()
    {
        if (SettingsWindow is { IsLoaded: true } existing)
        {
            existing.Activate();
            existing.Focus();
            return;
        }

        var window = new SettingsWindow(Host, this);
        window.Closed += (_, _) => SettingsWindow = null;
        SettingsWindow = window;
        window.Show();
        window.Activate();
    }

    private void OnSettingsChanged()
    {
        Ball.ApplyAppearance();
        if (!double.IsNaN(Host.Settings.BallLeft) || !double.IsNaN(Host.Settings.BallTop))
        {
            Ball.RestorePosition();
        }

        if (Panel.IsVisible)
        {
            Panel.ApplySize();
        }

        Tray.SetVisible(Host.Settings.ShowTrayIcon);
    }

    /// <summary>右键悬浮球弹出的简洁功能菜单。</summary>
    private void ShowBallContextMenu()
    {
        var menu = new ContextMenu
        {
            FontFamily = Theme.UiFont,
            FontSize = 13,
            Padding = new Thickness(4),
            HasDropShadow = true,
            PlacementTarget = Ball,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Mouse,
        };

        menu.Items.Add(MakeMenuItem(IsPanelVisible ? "隐藏点名面板" : "显示点名面板", () => TogglePanel(), isPrimary: true));
        menu.Items.Add(new Separator());
        menu.Items.Add(MakeMenuItem("人员管理", OpenManageWindow));
        menu.Items.Add(MakeMenuItem("设置", OpenSettingsWindow));
        menu.Items.Add(MakeMenuItem("恢复默认位置", () =>
        {
            Ball.PositionToDefault();
            Ball.SavePosition();
        }));
        menu.Items.Add(MakeMenuItem("重置面板位置", () =>
        {
            Host.Settings.ClearPanelPosition();
            Host.SaveSettings();
            if (Panel.IsVisible)
            {
                Panel.PositionBesideBall(Ball);
            }
        }));
        menu.Items.Add(new Separator());
        menu.Items.Add(MakeMenuItem("退出应用", ExitApplication, isDanger: true));

        // 让菜单出现在鼠标位置，且不抢焦点（在悬浮球上方弹出）。
        menu.IsOpen = true;
    }

    private static MenuItem MakeMenuItem(string header, Action action, bool isPrimary = false, bool isDanger = false)
    {
        var item = new MenuItem
        {
            Header = header,
            FontFamily = Theme.UiFont,
            FontSize = isPrimary ? 13 : 12.5,
            FontWeight = isPrimary ? FontWeights.SemiBold : FontWeights.Normal,
            Padding = new Thickness(10, 5, 10, 5),
        };

        if (isDanger)
        {
            item.Foreground = Theme.AccentError;
        }

        item.Click += (_, _) => action();
        return item;
    }

    public void ExitApplication()
    {
        if (_exiting)
        {
            return;
        }

        // 退出只能由用户主动在托盘/右键菜单里选择，属于明确的用户意图，
        // 因此不再二次确认，直接结束进程（验收要求：主动退出后进程正常结束）。
        _exiting = true;
        AppLog.Info("用户从菜单退出应用。");

        _topmostTimer?.Stop();
        try
        {
            Ball.SavePosition();
            Host.SaveSettings();
        }
        catch (Exception ex)
        {
            AppLog.Warn("退出前保存状态失败：" + ex.Message);
        }

        Tray.Dispose();
        try
        {
            ManageWindow?.Close();
        }
        catch (Exception ex)
        {
            AppLog.Warn("关闭人员管理窗口失败：" + ex.Message);
        }

        try
        {
            SettingsWindow?.Close();
        }
        catch (Exception ex)
        {
            AppLog.Warn("关闭设置窗口失败：" + ex.Message);
        }

        Panel.Hide();
        Ball.Hide();

        Application.Current.Shutdown();
    }

    public void Dispose()
    {
        _topmostTimer?.Stop();
        Tray.Dispose();
    }
}
