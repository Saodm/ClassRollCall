// 最小 WPF 探针：证明「.NET 运行时 + WPF 能真正创建并渲染一个窗口」。
// 写三个标记文件，分别对应用户能观察到的三个层次：
//   <marker>          Main 已运行（运行时初始化成功）
//   <marker>.window   Window.Loaded 触发（WPF 窗口已创建）
//   <marker>.rendered ContentRendered 触发（窗口内容已渲染）
// 窗口显示约 4 秒后自动关闭，退出码 0。
// 可加 --software 强制软件渲染（用于判断是否显卡/硬件加速层的问题）。
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace ProbeWpf
{
    public static class WpfProbeProgram
    {
        public static int Run(string[] args)
        {
            string marker = Path.Combine(AppContext.BaseDirectory, "probe-marker.txt");
            bool software = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--software", StringComparison.OrdinalIgnoreCase)) software = true;
                else if (string.Equals(args[i], "--marker", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    marker = args[i + 1];
                    i++;
                }
            }

            if (software)
            {
                try { RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly; } catch { }
            }

            string header =
                "Mode=wpf\r\n" +
                "SoftwareRendering=" + (software ? "yes" : "no") + "\r\n" +
                "Framework=" + RuntimeInformation.FrameworkDescription + "\r\n" +
                "Version=" + Environment.Version + "\r\n" +
                "OS=" + RuntimeInformation.OSDescription + "\r\n" +
                "OSVersion=" + Environment.OSVersion + "\r\n" +
                "Arch=" + RuntimeInformation.ProcessArchitecture + "\r\n" +
                "Time=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");

            try
            {
                string dir = Path.GetDirectoryName(marker);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(marker, "OK\r\n" + header);
            }
            catch { }

            try
            {
                var app = new Application();
                var window = new Window
                {
                    Title = "点名器探针 - " + RuntimeInformation.FrameworkDescription,
                    Width = 480,
                    Height = 280,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen
                };

                var panel = new StackPanel();
                panel.Children.Add(new TextBlock
                {
                    Text = "点名器 WPF 探针窗口",
                    FontSize = 20,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 16, 0, 8)
                });
                panel.Children.Add(new TextBlock
                {
                    Text = RuntimeInformation.FrameworkDescription + "\r\n" +
                           "渲染模式：" + (software ? "软件渲染（--software）" : "默认"),
                    FontSize = 14,
                    TextAlignment = TextAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                });
                panel.Children.Add(new TextBlock
                {
                    Text = "窗口出现约 4 秒后自动关闭，不会改动任何数据。",
                    FontSize = 12,
                    Foreground = Brushes.DimGray,
                    TextAlignment = TextAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 16, 0, 0)
                });
                window.Content = panel;

                window.Loaded += delegate
                {
                    try { File.WriteAllText(marker + ".window", "LOADED\r\n" + header + "\r\nAt=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")); }
                    catch { }
                };
                window.ContentRendered += delegate
                {
                    try { File.WriteAllText(marker + ".rendered", "RENDERED\r\n" + header + "\r\nAt=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")); }
                    catch { }
                };

                var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                timer.Tick += delegate
                {
                    timer.Stop();
                    try { window.Close(); } catch { }
                };
                timer.Start();

                app.Run(window);
                try { Console.WriteLine("PROBE_WPF_OK " + RuntimeInformation.FrameworkDescription); } catch { }
                return 0;
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(marker + ".error", ex.ToString()); } catch { }
                try { Console.Error.WriteLine("PROBE_WPF_EXCEPTION " + ex); } catch { }
                return 1;
            }
        }
    }
}
