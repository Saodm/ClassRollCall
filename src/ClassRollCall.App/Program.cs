using System.Threading;
using System.Windows;
using ClassRollCall.App.Services;
using ClassRollCall.Core;

namespace ClassRollCall.App;

/// <summary>
/// 应用入口。使用自定义 Main（而不是 App.xaml 的 StartupUri），
/// 以便在创建任何窗口前完成单实例检查、数据目录准备与自启动同步。
/// </summary>
public static class Program
{
    private const string SingleInstanceMutexName = @"Global\ClassRollCall.SingleInstance.v1";
    private const string ShowPanelEventName = @"Global\ClassRollCall.ShowPanel.v1";

    [STAThread]
    public static int Main(string[] args)
    {
        // 单文件发布时 Environment.ProcessPath 指向真实 EXE，用于注册开机自启动。
        AutoStartService.ExecutablePathOverride = Environment.ProcessPath;

        using var mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var createdNew);
        if (!createdNew)
        {
            // 已有实例在运行：通知它显示点名面板，然后安静退出，避免出现多个悬浮球。
            try
            {
                if (EventWaitHandle.TryOpenExisting(ShowPanelEventName, out var handle))
                {
                    handle.Set();
                    handle.Dispose();
                }
            }
            catch
            {
                // 忽略通知失败。
            }

            return 0;
        }

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}

/// <summary>应用：负责初始化容器、启动悬浮球、保持后台常驻。</summary>
public partial class App : Application
{
    internal static AppHost Host { get; private set; } = null!;

    internal static WindowManager Manager { get; private set; } = null!;

    private EventWaitHandle? _showPanelEvent;
    private Thread? _showPanelListener;
    private bool _shuttingDown;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        DispatcherUnhandledException += (_, args) =>
        {
            AppLog.Error("未处理的异常。", args.Exception);
            MessageBox.Show("程序遇到一个未处理的错误，但会在后台继续运行：\n\n" + args.Exception.Message,
                "课堂悬浮点名器", MessageBoxButton.OK, MessageBoxImage.Warning);
            args.Handled = true;
        };

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            AppLog.Error("AppDomain 未处理异常。", args.ExceptionObject as Exception);

        try
        {
            ConfigureWinForms();
            AppPaths.EnsureDirectories();
            AppLog.Info("应用启动。EXE=" + AutoStartService.GetExecutablePath());

            Host = AppHost.Create();
            PrepareFirstRun();

            Manager = new WindowManager(Host);
            Manager.Start();

            StartShowPanelListener();
        }
        catch (Exception ex)
        {
            AppLog.Error("启动失败。", ex);
            MessageBox.Show("启动失败：\n" + ex.Message + "\n\n日志位置：" + AppPaths.LogPath,
                "课堂悬浮点名器", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    /// <summary>首次启动：默认开启开机自启动、建立默认班级。</summary>
    private static void PrepareFirstRun()
    {
        var settings = Host.Settings;

        if (!settings.FirstRunCompleted)
        {
            settings.FirstRunCompleted = true;

            // 第一次启动默认启用开机自启动（写入当前用户注册表，无需管理员权限）。
            if (settings.AutoStart)
            {
                if (Host.AutoStart.Enable(out var error))
                {
                    AppLog.Info("首次启动：已启用开机自启动。");
                }
                else
                {
                    AppLog.Warn("首次启动启用开机自启动失败：" + error);
                }
            }

            Host.SaveSettings();
        }
        else
        {
            // 每次启动都把真实 EXE 路径同步，用户移动程序后自启动依然有效。
            string? syncError = null;
            var synced = !settings.AutoStart || Host.AutoStart.Sync(out syncError);
            if (settings.AutoStart && synced)
            {
                AppLog.Info("开机自启动路径已同步。");
            }
            else if (!string.IsNullOrEmpty(syncError))
            {
                AppLog.Warn("同步开机自启动失败：" + syncError);
            }
        }

        // 保证至少有一个班级（首次运行会建「示例班级」并写入示例名单）。
        SeedData.EnsureDemoData(Host);
        var classId = Host.CurrentClassId;
        if (settings.CurrentClassId != classId)
        {
            settings.CurrentClassId = classId;
            Host.SaveSettings();
        }
    }

    /// <summary>监听第二个实例发来的"显示点名面板"请求。</summary>
    private void StartShowPanelListener()
    {
        try
        {
            _showPanelEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program_ShowPanelEventName());
            _showPanelListener = new Thread(() =>
            {
                while (!_shuttingDown)
                {
                    try
                    {
                        if (!_showPanelEvent.WaitOne(TimeSpan.FromSeconds(2)))
                        {
                            continue;
                        }

                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            // 用户又双击了一次 EXE：只把悬浮球重新提到最上层，
                            // 不主动弹出点名面板 —— 课堂上正在放 PPT 时突然弹出面板会打断教学。
                            Manager.ShowBall();
                        }));
                    }
                    catch (ObjectDisposedException)
                    {
                        return;
                    }
                    catch (Exception ex)
                    {
                        AppLog.Warn("处理单实例消息失败：" + ex.Message);
                    }
                }
            })
            {
                IsBackground = true,
                Name = "ClassRollCall.ShowPanelListener",
            };
            _showPanelListener.Start();
        }
        catch (Exception ex)
        {
            AppLog.Warn("创建单实例监听失败：" + ex.Message);
        }
    }

    private static string Program_ShowPanelEventName() => @"Global\ClassRollCall.ShowPanel.v1";

    private static void ConfigureWinForms()
    {
        // 让托盘图标的右键菜单使用现代高 DPI 渲染。
        try
        {
            System.Windows.Forms.Application.EnableVisualStyles();
            System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);
        }
        catch
        {
            // 忽略。
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _shuttingDown = true;
        try
        {
            _showPanelEvent?.Set();
            _showPanelEvent?.Dispose();
            Manager?.Dispose();
        }
        catch
        {
            // 忽略退出阶段异常。
        }

        AppLog.Info("应用退出。");
        base.OnExit(e);
    }
}
