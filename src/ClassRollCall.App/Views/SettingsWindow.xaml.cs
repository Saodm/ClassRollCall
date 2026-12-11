using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ClassRollCall.App.Services;
using ClassRollCall.Core;

namespace ClassRollCall.App.Views;

/// <summary>
/// 设置窗口：所有修改实时保存并立即生效（悬浮球尺寸/不透明度/圆角、面板尺寸、开机自启动等）。
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly AppHost _host;
    private readonly WindowManager _manager;
    // XAML 加载时 Slider.Value 也会触发 ValueChanged，那时命名控件还没有赋值，
    // 因此默认是"加载中"，只有 LoadFromSettings 结束后才允许响应事件。
    private bool _loading = true;

    public SettingsWindow(AppHost host, WindowManager manager)
    {
        _host = host;
        _manager = manager;
        InitializeComponent();
        Loaded += (_, _) =>
        {
            var icon = AppIcon.Load();
            if (icon is not null)
            {
                Icon = icon;
            }

            LoadFromSettings();
        };
    }

    private void LoadFromSettings()
    {
        _loading = true;
        try
        {
            var settings = _host.Settings;

            BallSizeSlider.Value = settings.BallSize;
            BallOpacitySlider.Value = settings.BallOpacity;
            BallRadiusSlider.Value = settings.BallCornerRadius;

            UpdateBallSizeText();
            UpdateOpacityText();
            UpdateRadiusText();
            UpdateCornerPreview();

            PanelWidthSlider.Value = settings.PanelWidth;
            PanelHeightSlider.Value = settings.PanelHeight;
            NameFontSlider.Value = settings.NameFontSize;
            UpdatePanelTexts();

            AutoStartCheck.IsChecked = settings.AutoStart;
            TrayCheck.IsChecked = settings.ShowTrayIcon;
            AnimationCheck.IsChecked = settings.AnimationEnabled;
            TopmostCheck.IsChecked = settings.TopmostKeepAlive;

            UpdateAutoStartStatus();
            UpdateDataPathText();
        }
        finally
        {
            _loading = false;
        }
    }

    // ================= 悬浮球 =================

    private void OnBallSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading)
        {
            return;
        }

        var settings = _host.Settings;
        settings.BallSize = Round(BallSizeSlider.Value);
        settings.BallOpacity = Round(BallOpacitySlider.Value);
        settings.BallCornerRadius = Round(BallRadiusSlider.Value);
        settings.Clamp();

        UpdateBallSizeText();
        UpdateOpacityText();
        UpdateRadiusText();
        UpdateCornerPreview();

        _host.SaveSettings();
    }

    private void UpdateBallSizeText() =>
        BallSizeValue.Text = $"{_host.Settings.BallSize:0} px";

    private void UpdateOpacityText()
    {
        var value = _host.Settings.BallOpacity;
        BallOpacityValue.Text = $"{value:0}%";
        OpacityHint.Text = value >= 99
            ? "100% = 完全不透明（最醒目，遮挡 PPT 最多）"
            : $"当前 {value:0}% 不透明：数字越小越通透，越不容易遮挡课件内容";
    }

    private void UpdateRadiusText()
    {
        var value = _host.Settings.BallCornerRadius;
        BallRadiusValue.Text = $"{value:0}%";
        RadiusHint.Text = value >= 99
            ? "100% = 标准圆形"
            : value <= 1
                ? "0% = 直角矩形"
                : $"{value:0}% = 圆角矩形（想在圆形与方形之间切换就调这里）";
    }

    private void UpdateCornerPreview()
    {
        var size = 56.0;
        var radius = size / 2.0 * (_host.Settings.BallCornerRadius / 100.0);
        CornerPreview.CornerRadius = new CornerRadius(radius);
        CornerPreview.Width = size;
        CornerPreview.Height = size;
        CornerPreview.Opacity = Math.Clamp(_host.Settings.BallOpacity / 100.0, 0.2, 1);
    }

    private void OnResetBallAppearance(object sender, RoutedEventArgs e)
    {
        _host.Settings.ResetBallAppearance();
        _host.SaveSettings();
        LoadFromSettings();
    }

    private void OnResetBallPosition(object sender, RoutedEventArgs e)
    {
        _host.Settings.BallLeft = double.NaN;
        _host.Settings.BallTop = double.NaN;
        _host.Settings.ClearPanelPosition();
        _host.SaveSettings();
        _manager.Ball.PositionToDefault();
        _manager.Ball.SavePosition();
        if (_manager.IsPanelVisible)
        {
            _manager.Panel.PositionBesideBall(_manager.Ball);
        }

        MessageBox.Show(this, "悬浮球已回到主显示器右侧中间的位置。", "已恢复默认位置",
            MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // ================= 面板 =================

    private void OnPanelSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading)
        {
            return;
        }

        var settings = _host.Settings;
        settings.PanelWidth = Round(PanelWidthSlider.Value);
        settings.PanelHeight = Round(PanelHeightSlider.Value);
        settings.NameFontSize = Round(NameFontSlider.Value);
        settings.Clamp();

        UpdatePanelTexts();
        _host.SaveSettings();

        if (NameFontSlider.Value <= 0.5 && AutoFontCheck.IsChecked != true)
        {
            AutoFontCheck.IsChecked = true;
        }
    }

    private void UpdatePanelTexts()
    {
        PanelWidthValue.Text = $"{_host.Settings.PanelWidth:0} px";
        PanelHeightValue.Text = $"{_host.Settings.PanelHeight:0} px";
        var font = _host.Settings.NameFontSize;
        NameFontValue.Text = font <= 0.5 ? "自动适配" : $"{font:0} px";
        AutoFontCheck.IsChecked = font <= 0.5;
    }

    private void OnAutoFontChanged(object sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        _host.Settings.NameFontSize = AutoFontCheck.IsChecked == true ? 0 : Math.Max(24, PanelHeightSlider.Value * 0.3);
        _host.SaveSettings();
        LoadFromSettings();
    }

    private void OnResetPanelSize(object sender, RoutedEventArgs e)
    {
        _host.Settings.ResetPanelSize();
        _host.Settings.ClearPanelPosition();
        _host.SaveSettings();
        LoadFromSettings();
        if (_manager.IsPanelVisible)
        {
            _manager.Panel.ApplySize();
            _manager.Panel.PositionBesideBall(_manager.Ball);
        }
    }

    // ================= 系统 =================

    private void OnAutoStartChanged(object sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        var enabled = AutoStartCheck.IsChecked == true;
        var previous = _host.Settings.AutoStart;
        if (!_host.AutoStart.SetEnabled(enabled, out var error))
        {
            _loading = true;
            AutoStartCheck.IsChecked = previous;
            _loading = false;
            MessageBox.Show(this, error ?? "设置失败。", "开机自启动", MessageBoxButton.OK,
                MessageBoxImage.Warning);
            UpdateAutoStartStatus();
            return;
        }

        _host.Settings.AutoStart = enabled;
        _host.SaveSettings();
        UpdateAutoStartStatus();
    }

    private void OnTrayChanged(object sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        _host.Settings.ShowTrayIcon = TrayCheck.IsChecked == true;
        _host.SaveSettings();
    }

    private void OnAnimationChanged(object sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        _host.Settings.AnimationEnabled = AnimationCheck.IsChecked == true;
        _host.SaveSettings();
    }

    private void OnTopmostChanged(object sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        _host.Settings.TopmostKeepAlive = TopmostCheck.IsChecked == true;
        _host.SaveSettings();
    }

    /// <summary>托盘菜单切换自启动后，让设置窗口里的勾选状态与注册表保持同步。</summary>
    public void RefreshAutoStartState()
    {
        _loading = true;
        try
        {
            AutoStartCheck.IsChecked = _host.AutoStart.GetState().Enabled;
        }
        finally
        {
            _loading = false;
        }

        UpdateAutoStartStatus();
    }

    private void UpdateAutoStartStatus()
    {
        var state = _host.AutoStart.GetState();
        var exe = AutoStartService.GetExecutablePath();
        AutoStartStatus.Text = state.Enabled
            ? $"已启用：{state.Command}"
            : "未启用：Windows 登录后不会自动启动本程序。";
        AutoStartStatus.Foreground = state.Enabled
            ? new SolidColorBrush(Color.FromRgb(0x1F, 0x8A, 0x57))
            : new SolidColorBrush(Color.FromRgb(0x8A, 0x6D, 0x1F));

        ExePathText.Text = string.IsNullOrEmpty(exe) ? "（无法确定）" : exe;
    }

    private void UpdateDataPathText()
    {
        DataPathText.Text = AppPaths.DataDirectory;
        DbPathText.Text = Path.Combine(AppPaths.DataDirectory, "classrollcall.db")
                          + "    ·    settings.json";
    }

    private void OnOpenDataFolder(object sender, RoutedEventArgs e) => ManageWindow.OpenFolder(AppPaths.DataDirectory);

    private void OnResetAll(object sender, RoutedEventArgs e)
    {
        var result = MessageBox.Show(this,
            "确定要恢复全部默认设置吗？\n\n将重置：悬浮球尺寸 / 不透明度 / 圆角、面板尺寸与位置、字体、动画开关。\n学生名单与班级数据不会被删除。",
            "恢复全部默认设置", MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
        if (result != MessageBoxResult.OK)
        {
            return;
        }

        var fresh = new AppSettings
        {
            CurrentClassId = _host.Settings.CurrentClassId,
            FirstRunCompleted = _host.Settings.FirstRunCompleted,
            AutoStart = _host.Settings.AutoStart,
            ShowTrayIcon = _host.Settings.ShowTrayIcon,
        };

        _host.Settings.BallSize = fresh.BallSize;
        _host.Settings.BallOpacity = fresh.BallOpacity;
        _host.Settings.BallCornerRadius = fresh.BallCornerRadius;
        _host.Settings.BallLeft = double.NaN;
        _host.Settings.BallTop = double.NaN;
        _host.Settings.PanelWidth = fresh.PanelWidth;
        _host.Settings.PanelHeight = fresh.PanelHeight;
        _host.Settings.NameFontSize = 0;
        _host.Settings.ClearPanelPosition();
        _host.Settings.AnimationEnabled = true;
        _host.Settings.TopmostKeepAlive = true;
        _host.SaveSettings();

        _manager.Ball.ApplyAppearance();
        _manager.Ball.PositionToDefault();
        _manager.Ball.SavePosition();
        if (_manager.IsPanelVisible)
        {
            _manager.Panel.ApplySize();
            _manager.Panel.PositionBesideBall(_manager.Ball);
        }

        LoadFromSettings();
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private static double Round(double value) => Math.Round(value, 0);
}
