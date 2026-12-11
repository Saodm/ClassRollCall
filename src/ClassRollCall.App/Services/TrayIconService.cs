using ClassRollCall.Core;
using ClassRollCall.App.Views;
using Forms = System.Windows.Forms;

namespace ClassRollCall.App.Services;

/// <summary>
/// 系统托盘图标与菜单。只有用户在这里点「退出应用」才会真正结束进程。
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private readonly WindowManager _manager;
    private Forms.NotifyIcon? _notifyIcon;
    private Forms.ToolStripMenuItem? _panelItem;
    private Forms.ToolStripMenuItem? _autoStartItem;

    public TrayIconService(WindowManager manager) => _manager = manager;

    public void Show()
    {
        if (_notifyIcon is not null)
        {
            _notifyIcon.Visible = true;
            return;
        }

        var menu = new Forms.ContextMenuStrip
        {
            ShowImageMargin = false,
            Font = new System.Drawing.Font("Microsoft YaHei UI", 9F),
        };

        var panelItem = new Forms.ToolStripMenuItem("显示点名面板") { Font = new System.Drawing.Font("Microsoft YaHei UI", 9F, System.Drawing.FontStyle.Bold) };
        panelItem.Click += (_, _) => _manager.TogglePanel();
        menu.Items.Add(panelItem);
        _panelItem = panelItem;

        var ballItem = new Forms.ToolStripMenuItem("显示悬浮球");
        ballItem.Click += (_, _) => _manager.ShowBall();
        menu.Items.Add(ballItem);

        menu.Items.Add(new Forms.ToolStripSeparator());

        var manageItem = new Forms.ToolStripMenuItem("人员管理");
        manageItem.Click += (_, _) => _manager.OpenManageWindow();
        menu.Items.Add(manageItem);

        var settingsItem = new Forms.ToolStripMenuItem("设置");
        settingsItem.Click += (_, _) => _manager.OpenSettingsWindow();
        menu.Items.Add(settingsItem);

        menu.Items.Add(new Forms.ToolStripSeparator());

        var autoStartItem = new Forms.ToolStripMenuItem("开机自启动")
        {
            CheckOnClick = false,
            Checked = _manager.Host.Settings.AutoStart,
        };
        autoStartItem.Click += (_, _) => _manager.SetAutoStart(!_manager.Host.Settings.AutoStart);
        menu.Items.Add(autoStartItem);
        _autoStartItem = autoStartItem;

        menu.Items.Add(new Forms.ToolStripSeparator());

        var exitItem = new Forms.ToolStripMenuItem("退出应用");
        exitItem.Click += (_, _) => _manager.ExitApplication();
        menu.Items.Add(exitItem);

        menu.Opening += (_, _) => RefreshMenuState();

        var icon = AppIcon.LoadDrawingIcon();
        _notifyIcon = new Forms.NotifyIcon
        {
            Text = "课堂悬浮点名器",
            Icon = icon,
            Visible = true,
            ContextMenuStrip = menu,
        };

        _notifyIcon.DoubleClick += (_, _) => _manager.TogglePanel();
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                _manager.TogglePanel();
            }
        };

        AppLog.Info("托盘图标已启用。");
    }

    public void SetVisible(bool visible)
    {
        if (_notifyIcon is null)
        {
            if (visible)
            {
                Show();
            }

            return;
        }

        _notifyIcon.Visible = visible;
    }

    public void RefreshMenuState()
    {
        if (_panelItem is not null)
        {
            _panelItem.Text = _manager.IsPanelVisible ? "隐藏点名面板" : "显示点名面板";
        }

        if (_autoStartItem is not null)
        {
            _autoStartItem.Checked = _manager.IsAutoStartRegistered();
        }
    }

    public void ShowBalloon(string title, string text)
    {
        try
        {
            _notifyIcon?.ShowBalloonTip(3000, title, text, Forms.ToolTipIcon.Info);
        }
        catch
        {
            // 通知气泡失败可忽略。
        }
    }

    public void Dispose()
    {
        if (_notifyIcon is not null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _notifyIcon = null;
        }
    }
}
