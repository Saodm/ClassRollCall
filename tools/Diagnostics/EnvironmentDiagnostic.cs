using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Drawing;
using System.IO;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("课堂悬浮点名器 - 环境诊断")]
[assembly: AssemblyDescription("启动环境诊断工具（不依赖 PowerShell 脚本执行策略）")]
[assembly: AssemblyProduct("课堂悬浮点名器")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace RollCallDiagnostics
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            bool auto = false;
            bool testLaunch = false;
            string autoOut = null;
            foreach (string a in args)
            {
                if (string.Equals(a, "--auto", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "/auto", StringComparison.OrdinalIgnoreCase))
                {
                    auto = true;
                }
                else if (string.Equals(a, "--test-launch", StringComparison.OrdinalIgnoreCase))
                {
                    testLaunch = true;
                }
                else if (!a.StartsWith("-") && !a.StartsWith("/") && auto)
                {
                    autoOut = a;
                }
            }

            if (auto)
            {
                try
                {
                    string report = DiagnosticCollector.Collect(testLaunch);
                    string path = autoOut;
                    if (string.IsNullOrEmpty(path))
                    {
                        path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "诊断报告.txt");
                    }
                    File.WriteAllText(path, report, new UTF8Encoding(true));
                    return 0;
                }
                catch (Exception ex)
                {
                    try
                    {
                        File.WriteAllText(
                            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "诊断报告-错误.txt"),
                            ex.ToString(),
                            new UTF8Encoding(true));
                    }
                    catch { }
                    return 1;
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }
    }

    internal sealed class MainForm : Form
    {
        private readonly TextBox _reportBox;
        private readonly Button _btnRefresh;
        private readonly Button _btnSave;
        private readonly Button _btnLaunch;
        private readonly Button _btnFolder;
        private readonly Label _status;
        private readonly BackgroundWorker _worker;
        private string _report = string.Empty;

        public MainForm()
        {
            Text = "课堂悬浮点名器 - 环境诊断（无需 PowerShell）";
            Width = 1040;
            Height = 760;
            MinimumSize = new Size(760, 500);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9F);
            Icon = null;

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 56;

            _reportBox = new TextBox();
            _reportBox.Multiline = true;
            _reportBox.ReadOnly = true;
            _reportBox.ScrollBars = ScrollBars.Both;
            _reportBox.WordWrap = false;
            _reportBox.Font = new Font("Consolas", 9F);
            _reportBox.Dock = DockStyle.Fill;
            _reportBox.BackColor = Color.White;

            _btnRefresh = new Button();
            _btnRefresh.Text = "重新诊断";
            _btnRefresh.Width = 96;
            _btnRefresh.Height = 30;
            _btnRefresh.Location = new Point(12, 13);
            _btnRefresh.Click += delegate { StartCollect(); };

            _btnSave = new Button();
            _btnSave.Text = "保存报告...";
            _btnSave.Width = 96;
            _btnSave.Height = 30;
            _btnSave.Location = new Point(116, 13);
            _btnSave.Click += delegate { SaveReport(); };

            _btnLaunch = new Button();
            _btnLaunch.Text = "测试启动主程序";
            _btnLaunch.Width = 128;
            _btnLaunch.Height = 30;
            _btnLaunch.Location = new Point(220, 13);
            _btnLaunch.Click += delegate { TestLaunch(); };

            _btnFolder = new Button();
            _btnFolder.Text = "打开程序所在文件夹";
            _btnFolder.Width = 150;
            _btnFolder.Height = 30;
            _btnFolder.Location = new Point(356, 13);
            _btnFolder.Click += delegate
            {
                try
                {
                    Process.Start("explorer.exe", "\"" + AppDomain.CurrentDomain.BaseDirectory + "\"");
                }
                catch { }
            };

            _status = new Label();
            _status.AutoSize = false;
            _status.Width = 420;
            _status.Height = 24;
            _status.Location = new Point(520, 17);
            _status.TextAlign = ContentAlignment.MiddleLeft;
            _status.Text = "正在准备诊断...";

            bottom.Controls.Add(_btnRefresh);
            bottom.Controls.Add(_btnSave);
            bottom.Controls.Add(_btnLaunch);
            bottom.Controls.Add(_btnFolder);
            bottom.Controls.Add(_status);

            Controls.Add(_reportBox);
            Controls.Add(bottom);

            _worker = new BackgroundWorker();
            _worker.DoWork += delegate(object sender, DoWorkEventArgs e)
            {
                e.Result = DiagnosticCollector.Collect();
            };
            _worker.RunWorkerCompleted += delegate(object sender, RunWorkerCompletedEventArgs e)
            {
                _btnRefresh.Enabled = true;
                if (e.Error != null)
                {
                    _status.Text = "诊断发生错误";
                    _report = "诊断过程发生错误：" + Environment.NewLine + e.Error.ToString();
                    _reportBox.Text = _report;
                    return;
                }
                _report = (string)e.Result;
                _reportBox.Text = _report;
                _reportBox.SelectionStart = 0;
                _reportBox.SelectionLength = 0;
                _status.Text = "诊断完成。请点「保存报告...」或直接复制文本。";
                Load += delegate { };
            };

            Shown += delegate { StartCollect(); };
        }

        private void StartCollect()
        {
            if (_worker.IsBusy)
            {
                return;
            }
            _btnRefresh.Enabled = false;
            _status.Text = "正在诊断，请稍候（约 5–15 秒）...";
            _reportBox.Text = "正在收集信息，请稍候...";
            _worker.RunWorkerAsync();
        }

        private void SaveReport()
        {
            if (string.IsNullOrEmpty(_report))
            {
                return;
            }
            SaveFileDialog dialog = new SaveFileDialog();
            dialog.Filter = "文本文件 (*.txt)|*.txt|所有文件 (*.*)|*.*";
            dialog.FileName = "诊断报告-" + Environment.MachineName + "-" +
                              DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt";
            dialog.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }
            try
            {
                File.WriteAllText(dialog.FileName, _report, new UTF8Encoding(true));
                _status.Text = "已保存：" + dialog.FileName;
                MessageBox.Show(this, "报告已保存：\r\n" + dialog.FileName, "保存成功",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "保存失败：" + ex.Message, "保存失败",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void TestLaunch()
        {
            string exe = DiagnosticCollector.FindMainExe(AppDomain.CurrentDomain.BaseDirectory);
            if (exe == null)
            {
                MessageBox.Show(this,
                    "在当前文件夹（及其子文件夹）中没有找到「课堂悬浮点名器.exe」或「ClassRollCall.exe」。\r\n\r\n" +
                    "请把 环境诊断.exe 和主程序放在同一个文件夹后再试。",
                    "找不到主程序", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("测试启动主程序：");
            sb.AppendLine("  " + exe);
            sb.AppendLine();

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = exe;
            psi.UseShellExecute = false;
            psi.WorkingDirectory = Path.GetDirectoryName(exe);
            Process proc = null;
            try
            {
                proc = Process.Start(psi);
            }
            catch (Exception ex)
            {
                sb.AppendLine("启动时直接抛出异常（未能创建进程）：");
                sb.AppendLine("  " + ex.GetType().Name + ": " + ex.Message);
                sb.AppendLine("  HRESULT: 0x" + ex.HResult.ToString("X8"));
                _reportBox.Text = _reportBox.Text + "\r\n\r\n" + sb;
                MessageBox.Show(this, sb.ToString(), "测试结果", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (proc == null)
            {
                sb.AppendLine("Process.Start 返回 null（未能创建进程）。");
                _reportBox.Text = _reportBox.Text + "\r\n\r\n" + sb;
                MessageBox.Show(this, sb.ToString(), "测试结果", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            sb.AppendLine("已创建进程：PID=" + proc.Id);
            Thread.Sleep(9000);
            try
            {
                proc.Refresh();
                if (proc.HasExited)
                {
                    int code = proc.ExitCode;
                    sb.AppendLine("9 秒后：进程已经退出。");
                    sb.AppendLine("退出码 = " + code + "（0x" + code.ToString("X8") + "）");
                    if (code == -2147450721)
                    {
                        sb.AppendLine("退出码 0x8000809F = COR_E_EXTRACTING_SINGLEFILE：");
                        sb.AppendLine("单文件宿主无法把内部文件解压到临时目录（常见原因：%TEMP% 被限制、磁盘满、安全软件阻止）。");
                    }
                    else if (code == 0)
                    {
                        sb.AppendLine("退出码 0：通常是「已有实例在运行」后正常退出，或程序判断无需启动。");
                        sb.AppendLine("请检查任务管理器里是否已有 ClassRollCall / 课堂悬浮点名器 进程。");
                    }
                }
                else
                {
                    sb.AppendLine("9 秒后：进程仍在运行（启动成功）。");
                    sb.AppendLine("主窗口标题 = " + (proc.MainWindowTitle ?? "(无)"));
                    List<string> windows = WindowProbe.ListVisibleWindows(proc.Id);
                    sb.AppendLine("该进程的可见窗口：");
                    if (windows.Count == 0) sb.AppendLine("  (无)");
                    foreach (string w in windows) sb.AppendLine("  " + w);
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine("读取进程状态时出错：" + ex.Message);
            }

            _reportBox.Text = _reportBox.Text + "\r\n\r\n" + sb;
            MessageBox.Show(this, sb.ToString(), "测试结果", MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
    }

    internal static class WindowProbe
    {
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder text, int maxCount);
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

        public static List<string> ListVisibleWindows(int pid)
        {
            List<string> list = new List<string>();
            EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                uint p;
                GetWindowThreadProcessId(hWnd, out p);
                if (p == (uint)pid && IsWindowVisible(hWnd))
                {
                    StringBuilder title = new StringBuilder(512);
                    StringBuilder cls = new StringBuilder(256);
                    GetWindowText(hWnd, title, title.Capacity);
                    GetClassName(hWnd, cls, cls.Capacity);
                    list.Add("标题=\"" + title + "\" 窗口类=" + cls + " 句柄=0x" + hWnd.ToInt64().ToString("X"));
                }
                return true;
            }, IntPtr.Zero);
            return list;
        }
    }

    internal static class DiagnosticCollector
    {
        private static readonly StringBuilder Sb = new StringBuilder();

        private static void L(string text)
        {
            Sb.AppendLine(text);
        }

        private static void L()
        {
            Sb.AppendLine();
        }

        private static void Section(string title)
        {
            L();
            L("============================================================");
            L(" " + title);
            L("============================================================");
        }

        public static string Collect(bool testLaunch = false)
        {
            Sb.Length = 0;
            L("课堂悬浮点名器 - 启动环境诊断报告");
            L("生成时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            L("诊断程序: " + Application.ExecutablePath);
            L("诊断程序目录: " + AppDomain.CurrentDomain.BaseDirectory);
            L("当前工作目录: " + Environment.CurrentDirectory);
            L("（本诊断只读取信息，不修改系统；除临时写入测试文件外不写任何东西）");

            try { CollectSystem(); } catch (Exception ex) { L("  [collect system failed] " + ex.Message); }
            try { CollectPaths(); } catch (Exception ex) { L("  [collect paths failed] " + ex.Message); }
            try { CollectFiles(); } catch (Exception ex) { L("  [collect files failed] " + ex.Message); }
            try { CollectProcesses(); } catch (Exception ex) { L("  [collect processes failed] " + ex.Message); }
            try { CollectDataAndLogs(); } catch (Exception ex) { L("  [collect data failed] " + ex.Message); }
            try { CollectDotNet(); } catch (Exception ex) { L("  [collect dotnet failed] " + ex.Message); }
            try { CollectPoliciesAndSecurity(); } catch (Exception ex) { L("  [collect policy failed] " + ex.Message); }
            try { CollectInstalledSoftware(); } catch (Exception ex) { L("  [collect software failed] " + ex.Message); }
            try { CollectEventLogs(); } catch (Exception ex) { L("  [collect eventlog failed] " + ex.Message); }
            if (testLaunch)
            {
                try { CollectTestLaunch(); } catch (Exception ex) { L("  [test launch failed] " + ex.Message); }
            }

            Section("诊断结论提示（需结合实际结果判断）");
            L("1) 若「主程序文件」显示大小明显不是约 75–80 MB 或 SHA256 异常 -> 复制损坏/未复制完整。");
            L("2) 若「TEMP 可写」为否 或 临时目录被重定向 -> 单文件自解压版本会在显示窗口前静默退出；请用 方案1/方案2。");
            L("3) 若「.NET 运行时」为空且用的是 方案1 -> 需要安装 .NET 10 桌面运行时，或改用 方案2。");
            L("4) 若「AppLocker/WDAC/SRP 策略」有任何启用，或 Defender 的 ASR/受控文件夹/攻击面规则拦截 -> 添加排除项通常无效，需管理员改策略。");
            L("5) 若事件日志里出现 Application Error/.NET Runtime 事件 -> 按事件里的异常信息/退出码继续查。");
            L("6) 若事件日志里有 Defender 1121/1122 或 AppLocker 8004 或 CodeIntegrity 3033/3077 -> 就是被系统策略拦了。");
            L("7) 若都没有，请用 Process Monitor 按交接文档抓一次启动过程（看进程是否创建、在哪一步退出）。");
            L("8) 若测试启动主程序成功 -> 说明只是启动方式/路径/权限差异，对比成功和失败时的路径和用户。");
            L();
            L("报告结束。");
            return Sb.ToString();
        }

        private static bool IsAdmin()
        {
            try
            {
                WindowsIdentity id = WindowsIdentity.GetCurrent();
                WindowsPrincipal p = new WindowsPrincipal(id);
                return p.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }

        private static string Reg(string hive, string path, string name)
        {
            try
            {
                RegistryKey key = null;
                if (hive == "HKLM") key = Registry.LocalMachine.OpenSubKey(path, false);
                else if (hive == "HKCU") key = Registry.CurrentUser.OpenSubKey(path, false);
                if (key == null) return null;
                using (key)
                {
                    object v = key.GetValue(name);
                    return v == null ? null : Convert.ToString(v);
                }
            }
            catch { return null; }
        }

        private static void ShowReg(string hive, string path, string name)
        {
            string v = Reg(hive, path, name);
            if (v != null)
            {
                L("  [" + hive + "] " + path + "\\" + name + " = " + v);
            }
        }

        private static void CollectSystem()
        {
            Section("1. 系统与账户");
            try
            {
                L("计算机名: " + Environment.MachineName);
                L("当前用户: " + Environment.UserName);
                L("用户域名: " + Environment.UserDomainName);
                L("管理员权限: " + IsAdmin());
                L("交互式会话: " + Environment.UserInteractive);
                L("进程 64 位: " + Environment.Is64BitProcess + " ; 系统 64 位: " + Environment.Is64BitOperatingSystem);
                L("处理器数: " + Environment.ProcessorCount);
                L("系统目录: " + Environment.SystemDirectory);
                L("系统启动时间: " + (DateTime.Now - TimeSpan.FromMilliseconds(Environment.TickCount)).ToString("yyyy-MM-dd HH:mm"));
                L("OS(Environment): " + Environment.OSVersion);
                L("CLR: " + Environment.Version);

                string product = Reg("HKLM", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductName");
                string display = Reg("HKLM", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion");
                string build = Reg("HKLM", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild");
                string ubr = Reg("HKLM", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "UBR");
                string edition = Reg("HKLM", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "EditionID");
                L("注册表 OS: " + product + " | DisplayVersion=" + display + " | Build=" + build +
                  (string.IsNullOrEmpty(ubr) ? "" : "." + ubr) + " | Edition=" + edition);

                try
                {
                    using (ManagementObjectSearcher searcher =
                        new ManagementObjectSearcher("SELECT Manufacturer, Model, TotalPhysicalMemory FROM Win32_ComputerSystem"))
                    {
                        foreach (ManagementObject mo in searcher.Get())
                        {
                            L("机型: " + mo["Manufacturer"] + " / " + mo["Model"] +
                              " ; 内存: " + Math.Round(Convert.ToDouble(mo["TotalPhysicalMemory"]) / 1024.0 / 1024.0) + " MB");
                        }
                    }
                }
                catch (Exception ex) { L("机型读取失败: " + ex.Message); }

                try
                {
                    using (ManagementObjectSearcher searcher =
                        new ManagementObjectSearcher("SELECT Name, NumberOfCores, MaxClockSpeed FROM Win32_Processor"))
                    {
                        foreach (ManagementObject mo in searcher.Get())
                        {
                            L("CPU: " + mo["Name"] + " ; 核心数: " + mo["NumberOfCores"]);
                        }
                    }
                }
                catch (Exception ex) { L("CPU 读取失败: " + ex.Message); }

                try
                {
                    using (ManagementObjectSearcher searcher =
                        new ManagementObjectSearcher("SELECT Caption, Version, BuildNumber, OSArchitecture FROM Win32_OperatingSystem"))
                    {
                        foreach (ManagementObject mo in searcher.Get())
                        {
                            L("WMI OS: " + mo["Caption"] + " | " + mo["Version"] + " | Build " + mo["BuildNumber"] +
                              " | " + mo["OSArchitecture"]);
                        }
                    }
                }
                catch (Exception ex) { L("WMI OS 读取失败: " + ex.Message); }

                try
                {
                    WindowsIdentity id = WindowsIdentity.GetCurrent();
                    L("用户 SID/身份: " + id.Name + " ; 认证类型=" + id.AuthenticationType +
                      " ; TokenElevation=" + id.Owner);
                }
                catch { }
            }
            catch (Exception ex) { L("  [error] " + ex.Message); }
        }

        private static bool TestWrite(string directory, string label)
        {
            L(label + " 写入测试: " + (string.IsNullOrEmpty(directory) ? "(空路径)" : directory));
            if (string.IsNullOrEmpty(directory))
            {
                L("  跳过（目录未知）");
                return false;
            }
            try
            {
                if (!Directory.Exists(directory))
                {
                    L("  目录不存在");
                    return false;
                }
                string probe = Path.Combine(directory, ".diag-write-test-" + Guid.NewGuid().ToString("N") + ".tmp");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                L("  可写: 是");
                return true;
            }
            catch (Exception ex)
            {
                L("  可写: 否 -> " + ex.GetType().Name + ": " + ex.Message);
                return false;
            }
        }

        private static void CollectPaths()
        {
            Section("2. 环境变量与关键目录可写性");
            L("TEMP = " + Environment.GetEnvironmentVariable("TEMP"));
            L("TMP  = " + Environment.GetEnvironmentVariable("TMP"));
            L("LOCALAPPDATA = " + Environment.GetEnvironmentVariable("LOCALAPPDATA"));
            L("APPDATA = " + Environment.GetEnvironmentVariable("APPDATA"));
            L("USERPROFILE = " + Environment.GetEnvironmentVariable("USERPROFILE"));
            L("HOMEDRIVE/HOMEPATH = " + Environment.GetEnvironmentVariable("HOMEDRIVE") + Environment.GetEnvironmentVariable("HOMEPATH"));
            L("SystemRoot = " + Environment.GetEnvironmentVariable("SystemRoot"));
            L("DOTNET_BUNDLE_EXTRACT_BASE_DIR = " + (Environment.GetEnvironmentVariable("DOTNET_BUNDLE_EXTRACT_BASE_DIR") ?? "(未设置)"));
            L("Path.GetTempPath() = " + Path.GetTempPath());
            L();

            TestWrite(Path.GetTempPath(), "TEMP(实际)");
            TestWrite(Environment.GetEnvironmentVariable("TEMP"), "TEMP(环境变量)");
            TestWrite(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LOCALAPPDATA");
            TestWrite(AppDomain.CurrentDomain.BaseDirectory, "诊断程序所在目录");
            TestWrite(Path.GetDirectoryName(Application.ExecutablePath), "诊断程序所在目录(实际)");
            TestWrite(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "桌面");
            string mainExe = FindMainExe(AppDomain.CurrentDomain.BaseDirectory);
            if (mainExe != null)
            {
                TestWrite(Path.GetDirectoryName(mainExe), "主程序所在目录");
            }
            else
            {
                L("主程序所在目录 写入测试: 跳过（未找到主程序）");
            }
            L();

            try
            {
                DriveInfo[] drives = DriveInfo.GetDrives();
                foreach (DriveInfo d in drives)
                {
                    if (d.IsReady)
                    {
                        L("磁盘 " + d.Name + " | 总 " + Math.Round(d.TotalSize / 1024.0 / 1024.0 / 1024.0, 1) +
                          " GB | 可用 " + Math.Round(d.AvailableFreeSpace / 1024.0 / 1024.0 / 1024.0, 1) + " GB");
                    }
                }
            }
            catch (Exception ex) { L("磁盘信息读取失败: " + ex.Message); }

            try
            {
                L("用户 shell 文件夹重定向（HKCU User Shell Folders）:");
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders", false))
                {
                    if (key != null)
                    {
                        foreach (string name in key.GetValueNames())
                        {
                            string v = Convert.ToString(key.GetValue(name));
                            if (name.IndexOf("Local AppData", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                name.IndexOf("Desktop", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                name.IndexOf("Personal", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                name.IndexOf("Cache", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                L("  " + name + " = " + v);
                            }
                        }
                    }
                    else L("  (无法读取)");
                }
            }
            catch (Exception ex) { L("  读取失败: " + ex.Message); }
        }

        public static string FindMainExe(string baseDir)
        {
            try
            {
                string[] direct = new string[] { "课堂悬浮点名器.exe", "ClassRollCall.exe" };
                foreach (string n in direct)
                {
                    string p = Path.Combine(baseDir, n);
                    if (File.Exists(p)) return p;
                }

                // 逐个常见子目录找
                string[] dirs = new string[] { "先试这个", "如果双击没反应-用这个",
                    @"如果双击没反应-用这个\方案1-小体积", @"如果双击没反应-用这个\方案2-最保险",
                    "方案1-小体积", "方案2-最保险" };
                foreach (string d in dirs)
                {
                    foreach (string n in direct)
                    {
                        string p = Path.Combine(Path.Combine(baseDir, d), n);
                        if (File.Exists(p)) return p;
                    }
                }

                // 递归 3 层兜底（排除 bin/obj 等）
                string[] found = Directory.GetFiles(baseDir, "*.exe", SearchOption.AllDirectories);
                foreach (string p in found)
                {
                    string name = Path.GetFileName(p);
                    if (string.Equals(name, "课堂悬浮点名器.exe", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(name, "ClassRollCall.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        return p;
                    }
                }
            }
            catch { }
            return null;
        }

        private static string HashFile(string path)
        {
            try
            {
                using (FileStream stream = File.OpenRead(path))
                using (SHA256 sha = SHA256.Create())
                {
                    byte[] hash = sha.ComputeHash(stream);
                    StringBuilder sb = new StringBuilder();
                    foreach (byte b in hash) sb.Append(b.ToString("X2"));
                    return sb.ToString();
                }
            }
            catch (Exception ex) { return "(hash failed: " + ex.Message + ")"; }
        }

        private static string ReadAds(string path, string streamName)
        {
            try
            {
                string ads = path + ":" + streamName;
                if (File.Exists(ads))
                {
                    return File.ReadAllText(ads);
                }
                return "(无)";
            }
            catch (Exception ex) { return "(读取失败: " + ex.Message + ")"; }
        }

        private static void ShowFile(string label, string path)
        {
            L(label + ": " + path);
            if (!File.Exists(path))
            {
                L("  不存在");
                return;
            }
            try
            {
                FileInfo fi = new FileInfo(path);
                L("  大小: " + fi.Length + " 字节 (" + Math.Round(fi.Length / 1024.0 / 1024.0, 2) + " MB) ; 修改时间: " +
                  fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss"));
                L("  SHA256: " + HashFile(path));
                try
                {
                    FileVersionInfo vi = FileVersionInfo.GetVersionInfo(path);
                    L("  版本: File=" + vi.FileVersion + " Product=" + vi.ProductVersion +
                      " 名称=" + vi.ProductName + " 公司=" + vi.CompanyName);
                }
                catch { }
                L("  Zone.Identifier (Mark of the Web): " + ReadAds(path, "Zone.Identifier"));
                try
                {
                    System.Security.Cryptography.X509Certificates.X509Certificate cert =
                        System.Security.Cryptography.X509Certificates.X509Certificate.CreateFromSignedFile(path);
                    L("  数字签名: " + cert.Subject);
                }
                catch
                {
                    L("  数字签名: (未签名)");
                }
            }
            catch (Exception ex) { L("  读取文件信息失败: " + ex.Message); }
        }

        private static void CollectFiles()
        {
            Section("3. 主程序文件（是否完整、是否被标记为下载文件、是否有签名）");
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string exe = FindMainExe(baseDir);
            if (exe == null)
            {
                L("未找到主程序 课堂悬浮点名器.exe 或 ClassRollCall.exe（请确认与诊断程序放在一起）");
            }
            else
            {
                ShowFile("找到主程序", exe);
            }

            L();
            L("同目录/常见子目录中的其它可执行文件:");
            string[] dirs = new string[] { baseDir, Path.Combine(baseDir, "先试这个"),
                Path.Combine(baseDir, @"如果双击没反应-用这个\方案1-小体积"),
                Path.Combine(baseDir, @"如果双击没反应-用这个\方案2-最保险"),
                Path.Combine(baseDir, "方案1-小体积"),
                Path.Combine(baseDir, "方案2-最保险") };
            foreach (string d in dirs)
            {
                if (Directory.Exists(d))
                {
                    foreach (string p in Directory.GetFiles(d, "*.exe"))
                    {
                        ShowFile("  " + Path.GetFileName(p), p);
                    }
                }
            }
            L();
            L("重要判断:");
            L("  · 单文件版大小应约 75–77 MB；若明显更小，说明复制/解压不完整。");
            L("  · 方案1 主程序约 18 MB，旁边必须要有 e_sqlite3.dll。");
            L("  · 方案2 是文件夹，需整套文件，不能只拿一个 exe。");
            L("  · Zone.Identifier 非空说明文件带“来自Internet”标记，首次运行可能触发 SmartScreen/安全提示。");
        }

        private static void CollectProcesses()
        {
            Section("4. 相关进程（是否已有实例在运行）");
            try
            {
                Process[] procs = Process.GetProcesses();
                int count = 0;
                foreach (Process p in procs)
                {
                    string name = p.ProcessName ?? "";
                    if (name.IndexOf("ClassRollCall", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("点名", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("环境诊断", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        count++;
                        L("PID=" + p.Id + " 名称=" + name + " 标题=" + (p.MainWindowTitle ?? ""));
                        try { L("  路径=" + p.MainModule.FileName); } catch { }
                        try { L("  启动时间=" + p.StartTime.ToString("yyyy-MM-dd HH:mm:ss") + " 内存=" + Math.Round(p.WorkingSet64 / 1024.0 / 1024.0, 1) + " MB"); } catch { }
                        List<string> wins = WindowProbe.ListVisibleWindows(p.Id);
                        foreach (string w in wins) L("  窗口: " + w);
                    }
                    p.Dispose();
                }
                if (count == 0) L("(没有找到 ClassRollCall / 点名 / 环境诊断 相关进程)");
            }
            catch (Exception ex) { L("进程枚举失败: " + ex.Message); }

            L();
            L("--- 单实例互斥体 Global\\ClassRollCall.SingleInstance.v1 ---");
            L("程序用命名互斥体保证只运行一个实例。若它已被占用，新启动的实例会立刻以退出码 0 静默退出，");
            L("表现为“双击没反应”。（占用者可能在别的会话里，进程列表里看不到。）");
            bool existed = false;
            try
            {
                Mutex m;
                existed = Mutex.TryOpenExisting(@"Global\ClassRollCall.SingleInstance.v1", out m);
                if (existed)
                {
                    L("  互斥体现在被占用 -> 说明已有一个实例（可能在另一个用户会话/桌面下）。");
                    m.Dispose();
                }
                else
                {
                    L("  互斥体未被占用（当前会话内没有实例在运行）。");
                }
            }
            catch (Exception ex)
            {
                L("  检测互斥体失败: " + ex.GetType().Name + ": " + ex.Message);
                L("  （可能是权限不足或安全策略限制；无法据此判断，但可继续看其它项）");
            }

            L();
            L("--- 当前会话/终端会话信息 ---");
            try
            {
                L("  当前进程会话 ID: " + Process.GetCurrentProcess().SessionId);
                L("  当前用户交互式: " + Environment.UserInteractive);
                Process[] sessions = Process.GetProcessesByName("explorer");
                L("  explorer.exe 进程数: " + sessions.Length);
                foreach (Process e in sessions)
                {
                    try { L("    explorer PID=" + e.Id + " 会话=" + e.SessionId); } catch { }
                    e.Dispose();
                }
            }
            catch (Exception ex) { L("  会话信息读取失败: " + ex.Message); }
        }

        private static void ReadLogTail(string path)
        {
            L("日志: " + path);
            if (!File.Exists(path)) { L("  (不存在)"); return; }
            try
            {
                FileInfo fi = new FileInfo(path);
                L("  大小=" + fi.Length + " 修改时间=" + fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss"));
                List<string> lines = new List<string>();
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (StreamReader reader = new StreamReader(fs, Encoding.UTF8))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        lines.Add(line);
                    }
                }
                int start = Math.Max(0, lines.Count - 40);
                for (int i = start; i < lines.Count; i++)
                {
                    L("  " + lines[i]);
                }
            }
            catch (Exception ex) { L("  读取失败: " + ex.Message); }
        }

        private static void CollectDataAndLogs()
        {
            Section("5. 程序数据目录与日志");
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string dataDir = Path.Combine(local, "ClassRollCall");
            L("标准数据目录: " + dataDir + " 存在=" + Directory.Exists(dataDir));
            if (Directory.Exists(dataDir))
            {
                foreach (string f in Directory.GetFiles(dataDir))
                {
                    L("  " + Path.GetFileName(f) + " " + new FileInfo(f).Length + " bytes");
                }
                string settings = Path.Combine(dataDir, "settings.json");
                if (File.Exists(settings))
                {
                    try { L("settings.json 内容:"); L(File.ReadAllText(settings, Encoding.UTF8)); }
                    catch (Exception ex) { L("  读取 settings 失败: " + ex.Message); }
                }
            }
            ReadLogTail(Path.Combine(dataDir, "logs", "app.log"));
            L();
            L("备用/保底日志位置检查:");
            string[] failsafe = new string[]
            {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "启动日志.txt"),
                Path.Combine(local, "ClassRollCall", "logs", "启动日志.txt"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "课堂悬浮点名器-启动日志.txt"),
                Path.Combine(Path.GetTempPath(), "ClassRollCall-启动日志.txt")
            };
            foreach (string p in failsafe)
            {
                if (File.Exists(p)) ReadLogTail(p);
                else L("  " + p + " (不存在)");
            }
            L();
            L("启动项注册表 HKCU\\...\\Run\\ClassRollCall:");
            try
            {
                object v = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Run", false) == null
                    ? null : (Registry.CurrentUser.OpenSubKey(
                        @"Software\Microsoft\Windows\CurrentVersion\Run", false).GetValue("ClassRollCall"));
                L("  " + (v == null ? "(无)" : Convert.ToString(v)));
            }
            catch (Exception ex) { L("  读取失败: " + ex.Message); }
        }

        private static void RunAndCapture(string file, string arguments, int timeoutMs, out string output, out string error)
        {
            output = "";
            error = "";
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = file;
                psi.Arguments = arguments;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                Process p = Process.Start(psi);
                if (p == null) { error = "无法启动进程"; return; }
                string stdout = p.StandardOutput.ReadToEnd();
                string stderr = p.StandardError.ReadToEnd();
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(); } catch { }
                    error = "超时";
                }
                output = stdout;
                error = error + stderr;
                p.Dispose();
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
        }

        private static void CollectDotNet()
        {
            Section("6. .NET 运行时");
            string release = Reg("HKLM", @"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full", "Release");
            L(".NET Framework 4.x Release = " + (release ?? "(未读取到)"));
            if (!string.IsNullOrEmpty(release))
            {
                try
                {
                    int r = int.Parse(release);
                    string ver = r >= 533320 ? "4.8.1+" : r >= 528040 ? "4.8" : r >= 461808 ? "4.7.2" : r >= 461308 ? "4.7.1" : r >= 460798 ? "4.7" : "旧版本";
                    L("  -> .NET Framework " + ver);
                }
                catch { }
            }

            string dotnetExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet\\dotnet.exe");
            L("dotnet.exe 存在: " + File.Exists(dotnetExe) + " (" + dotnetExe + ")");
            if (File.Exists(dotnetExe))
            {
                string o; string e;
                RunAndCapture(dotnetExe, "--list-runtimes", 15000, out o, out e);
                L("dotnet --list-runtimes:");
                L(o);
                if (!string.IsNullOrEmpty(e)) L("stderr: " + e);
            }

            string shared = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet\\shared");
            L();
            L("Program Files\\dotnet\\shared 目录:");
            if (Directory.Exists(shared))
            {
                foreach (string dir in Directory.GetDirectories(shared))
                {
                    L("  " + Path.GetFileName(dir));
                    foreach (string v in Directory.GetDirectories(dir))
                    {
                        L("    " + Path.GetFileName(v));
                    }
                }
            }
            else L("  (不存在)");

            L();
            L("说明：");
            L("  · 单文件自包含版 与 方案2 不需要安装 .NET；");
            L("  · 方案1（框架依赖）需要 WindowsDesktop 运行时（如 10.x 或 8.x）。");
        }

        private static void CollectPoliciesAndSecurity()
        {
            Section("7. 系统策略与安全软件（这类原因“加排除项”通常无效）");

            try
            {
                L("--- AppLocker / SRP ---");
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\AppLocker", false))
                {
                    if (k == null) L("AppLocker 策略键: 不存在");
                    else
                    {
                        L("AppLocker 策略键存在，值/子键:");
                        foreach (string v in k.GetValueNames()) L("  " + v + " = " + k.GetValue(v));
                        foreach (string s in k.GetSubKeyNames()) L("  子键 " + s);
                    }
                }
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\Safer\CodeIdentifiers", false))
                {
                    if (k == null) L("SRP (Safer) 策略键: 不存在");
                    else
                    {
                        L("SRP 策略键存在:");
                        foreach (string v in k.GetValueNames()) L("  " + v + " = " + k.GetValue(v));
                    }
                }
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\Safer", false))
                {
                    if (k != null)
                    {
                        L("Safer 子键: " + string.Join(", ", k.GetSubKeyNames()));
                    }
                }
            }
            catch (Exception ex) { L("  策略读取失败: " + ex.Message); }

            try
            {
                L("--- 常见“运行限制”注册表（软件限制策略 / 不执行 / 浏览器下载限制） ---");
                ShowReg("HKLM", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer", "DisallowRun");
                ShowReg("HKLM", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer", "DisallowRunWin");
                ShowReg("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer", "DisallowRun");
                ShowReg("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\Safer\CodeIdentifiers", "TransparentEnabled");
                ShowReg("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\Safer\CodeIdentifiers", "DefaultLevel");
                ShowReg("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\Safer\CodeIdentifiers", "PolicyScope");
                ShowReg("HKCU", @"SOFTWARE\Policies\Microsoft\Windows\Safer\CodeIdentifiers", "TransparentEnabled");
                // 列出 CodeIdentifiers\0\Paths 的规则（SRP 的路径规则）
                try
                {
                    using (RegistryKey srp = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\Safer\CodeIdentifiers", false))
                    {
                        if (srp != null)
                        {
                            foreach (string sub in srp.GetSubKeyNames())
                            {
                                using (RegistryKey level = srp.OpenSubKey(sub, false))
                                {
                                    if (level == null) continue;
                                    using (RegistryKey paths = level.OpenSubKey("Paths", false))
                                    {
                                        if (paths == null) continue;
                                        foreach (string rule in paths.GetSubKeyNames())
                                        {
                                            using (RegistryKey r = paths.OpenSubKey(rule, false))
                                            {
                                                if (r == null) continue;
                                                L("    SRP 路径规则: " + (r.GetValue("ItemData") ?? "") +
                                                  " | SaferFlags=" + (r.GetValue("SaferFlags") ?? ""));
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                catch (Exception ex) { L("    SRP 规则枚举失败: " + ex.Message); }
                ShowReg("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\Explorer", "NoDriveTypeAutoRun");
                ShowReg("HKLM", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA");
                ShowReg("HKLM", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "ConsentPromptBehaviorAdmin");
            }
            catch (Exception ex) { L("  运行限制读取失败: " + ex.Message); }

            try
            {
                L("--- 服务状态（AppIDSvc / 鸿合 / 希沃 / 冰点 / UWF 等） ---");
                ServiceController[] services = ServiceController.GetServices();
                string[] keys = new string[] { "appidsvc", "hitevision", "hite", "seewo", "希沃", "鸿合", "deep freeze", "deepfreeze", "冰点", "uwf", "writefilter", "restore", "还原", "cloud", "云", "edus", "课堂", "极域", "topdomain" };
                foreach (ServiceController s in services)
                {
                    string name = (s.ServiceName + " " + s.DisplayName).ToLowerInvariant();
                    bool match = false;
                    foreach (string k in keys) { if (name.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0) { match = true; break; } }
                    if (match)
                    {
                        string status;
                        try { status = s.Status.ToString(); } catch { status = "?"; }
                        L("  " + s.ServiceName + " | " + s.DisplayName + " | " + status);
                    }
                    s.Dispose();
                }
            }
            catch (Exception ex) { L("  服务枚举失败: " + ex.Message); }

            try
            {
                L("--- 杀毒软件（SecurityCenter2） ---");
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    @"\\.\root\SecurityCenter2", "SELECT displayName, productState, pathToSignedProductExe FROM AntiVirusProduct"))
                {
                    foreach (ManagementObject mo in searcher.Get())
                    {
                        L("  " + mo["displayName"] + " | state=" + mo["productState"] + " | " + mo["pathToSignedProductExe"]);
                    }
                }
            }
            catch (Exception ex) { L("  SecurityCenter2 读取失败: " + ex.Message); }

            try
            {
                string powershell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
                L("--- 通过 PowerShell -Command 读取 Defender 状态（不依赖脚本执行策略） ---");
                if (File.Exists(powershell))
                {
                    string cmd = "try { Get-MpComputerStatus | Select-Object AntivirusEnabled,RealTimeProtectionEnabled,BehaviorMonitorEnabled,IoavProtectionEnabled,IsTamperProtected,AMServiceEnabled | Format-List; " +
                                 "Get-MpPreference | Select-Object ExclusionPath,ExclusionProcess,ExclusionExtension,AttackSurfaceReductionRules_Ids,AttackSurfaceReductionRules_Actions,EnableControlledFolderAccess | Format-List } catch { Write-Output ('ERR: ' + $_.Exception.Message) }";
                    string o; string e;
                    RunAndCapture(powershell, "-NoProfile -Command \"" + cmd.Replace("\"", "\\\"") + "\"", 20000, out o, out e);
                    L(o);
                    if (!string.IsNullOrEmpty(e)) L("stderr: " + e);
                }
                else L("  powershell.exe 不存在");
            }
            catch (Exception ex) { L("  Defender 查询失败: " + ex.Message); }

            try
            {
                L("--- 受控文件夹访问/攻击面/规则事件，仅提示（详见第 9 节事件日志） ---");
                L("--- WDAC 策略文件 ---");
                string active = Path.Combine(Environment.SystemDirectory, @"CodeIntegrity\CiPolicies\Active");
                if (Directory.Exists(active))
                {
                    string[] files = Directory.GetFiles(active, "*.cip");
                    if (files.Length == 0) L("  (没有 .cip 文件)");
                    foreach (string f in files) L("  " + Path.GetFileName(f) + " " + new FileInfo(f).Length + " bytes");
                }
                else L("  " + active + " 不存在");
                L("Smart App Control 状态: " + (Reg("HKLM", @"SYSTEM\CurrentControlSet\Control\CI\Policy", "VerifiedAndReputablePolicyState") ?? "(无键)"));
            }
            catch (Exception ex) { L("  WDAC 读取失败: " + ex.Message); }
        }

        private static void CollectInstalledSoftware()
        {
            Section("8. 已安装软件（查找课堂管控/还原/杀毒/教学软件）");
            string[] keys = new string[] {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Installer\UserData\S-1-5-18\Products" };
            string[] words = new string[] { "hite", "seewo", "希沃", "鸿合", "鸿合", "冰点", "deep freeze", "还原", "极域", "电子教室", "白板", "课堂", "学校", "云桌面", "云教室", "教学", "管控", "360", "火绒", "管家", "杀毒", "卡巴斯基", "kaspersky", "eset", "symantec", "mcafee", "trend", "金山", "瑞星", "江民", "深信服", "sangfor", "锐捷", "联想", "lenovo", "班" };
            try
            {
                foreach (string root in new string[] { "HKLM", "HKCU" })
                {
                    RegistryKey baseKey = root == "HKLM" ? Registry.LocalMachine : Registry.CurrentUser;
                    foreach (string sub in keys)
                    {
                        try
                        {
                            using (RegistryKey k = baseKey.OpenSubKey(sub, false))
                            {
                                if (k == null) continue;
                                foreach (string name in k.GetSubKeyNames())
                                {
                                    try
                                    {
                                        using (RegistryKey item = k.OpenSubKey(name, false))
                                        {
                                            if (item == null) continue;
                                            string display = Convert.ToString(item.GetValue("DisplayName"));
                                            if (string.IsNullOrEmpty(display)) continue;
                                            string lower = display.ToLowerInvariant();
                                            bool match = false;
                                            foreach (string w in words) { if (lower.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0) { match = true; break; } }
                                            if (match)
                                            {
                                                L("  [" + root + "] " + display + " | " + (item.GetValue("DisplayVersion") ?? "") + " | " + (item.GetValue("InstallLocation") ?? ""));
                                            }
                                        }
                                    }
                                    catch { }
                                }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch (Exception ex) { L("  读取已安装软件失败: " + ex.Message); }
        }

        private static string EventMessage(EventRecord record)
        {
            try
            {
                string msg = record.FormatDescription();
                if (string.IsNullOrEmpty(msg)) return "";
                msg = msg.Replace("\r", " ").Replace("\n", " ");
                if (msg.Length > 700) msg = msg.Substring(0, 700) + "...";
                return msg;
            }
            catch { return "(无法格式化消息)"; }
        }

        private static void ReadLog(string logName, string keywords, int max)
        {
            L("--- 事件日志: " + logName + " ---");
            try
            {
                string query = "*[System[TimeCreated[timediff(@SystemTime) <= 604800000]]]";
                EventLogQuery q = new EventLogQuery(logName, PathType.LogName, query);
                using (EventLogReader reader = new EventLogReader(q))
                {
                    int shown = 0;
                    int scanned = 0;
                    EventRecord rec;
                    while (shown < max && scanned < 1500 && (rec = reader.ReadEvent()) != null)
                    {
                        scanned++;
                        try
                        {
                            string msg = EventMessage(rec);
                            string provider = "";
                            try { provider = rec.ProviderName ?? ""; } catch { }
                            bool match = false;
                            string combined = (provider + " " + msg).ToLowerInvariant();
                            if (string.IsNullOrEmpty(keywords)) match = true;
                            else
                            {
                                string[] parts = keywords.Split('|');
                                foreach (string p in parts) { if (combined.IndexOf(p.Trim(), StringComparison.OrdinalIgnoreCase) >= 0) { match = true; break; } }
                            }
                            if (match)
                            {
                                string ts = "";
                                try { ts = rec.TimeCreated.HasValue ? rec.TimeCreated.Value.ToString("yyyy-MM-dd HH:mm:ss") : "?"; } catch { }
                                L("  [" + ts + "] ID=" + rec.Id + " 来源=" + provider + " 级别=" + rec.LevelDisplayName);
                                L("    " + msg);
                                shown++;
                            }
                        }
                        finally { rec.Dispose(); }
                    }
                    if (shown == 0) L("  (最近 7 天没有匹配事件)");
                }
            }
            catch (Exception ex)
            {
                L("  无法读取该日志: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static void CollectTestLaunch()
        {
            Section("10. 自动测试启动主程序（关键证据）");
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string exe = FindMainExe(baseDir);
            if (exe == null)
            {
                L("未找到主程序，跳过测试。请确认 环境诊断.exe 与主程序放在一起。");
                return;
            }

            L("将启动： " + exe);
            L("工作目录： " + Path.GetDirectoryName(exe));
            L("启动前后各等几秒，观察进程是否存活、是否出现窗口、退出码是什么。");
            L("注意：如果主程序已经有一个实例在运行，它会立刻以退出码 0 退出（单实例保护）。");
            L();

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = exe;
            psi.WorkingDirectory = Path.GetDirectoryName(exe);
            psi.UseShellExecute = false;

            Process proc = null;
            try
            {
                proc = Process.Start(psi);
            }
            catch (Exception ex)
            {
                L("Process.Start 抛出异常： " + ex.GetType().Name + ": " + ex.Message);
                L("  HResult=0x" + ex.HResult.ToString("X8"));
                return;
            }

            if (proc == null)
            {
                L("Process.Start 返回 null：未能创建进程。");
                return;
            }

            L("进程已创建： PID=" + proc.Id);
            Thread.Sleep(3000);
            try
            {
                int exitCode = -1;
                bool exited = proc.HasExited;
                if (!exited)
                {
                    proc.Refresh();
                    if (proc.MainWindowHandle != IntPtr.Zero)
                    {
                        L("3 秒时：进程存活，主窗口 = \"" + (proc.MainWindowTitle ?? "") + "\"");
                    }
                    else
                    {
                        L("3 秒时：进程存活（主窗口句柄暂为 0，可能还在初始化或属于托盘程序）");
                    }
                }
                else
                {
                    exitCode = proc.ExitCode;
                    L("3 秒时：进程已退出，退出码 = " + exitCode + " (0x" + exitCode.ToString("X8") + ")");
                }

                if (!exited)
                {
                    Thread.Sleep(9000);
                    proc.Refresh();
                    if (proc.HasExited)
                    {
                        exitCode = proc.ExitCode;
                        L("12 秒时：进程已退出，退出码 = " + exitCode + " (0x" + exitCode.ToString("X8") + ")");
                    }
                    else
                    {
                        L("12 秒时：进程仍在运行（启动成功）。");
                        L("  主窗口标题: " + (proc.MainWindowTitle ?? "(无)"));
                        List<string> windows = WindowProbe.ListVisibleWindows(proc.Id);
                        L("  可见窗口数: " + windows.Count);
                        foreach (string w in windows) L("    " + w);
                    }
                }

                // 解释退出码
                if (exited || (proc.HasExited))
                {
                    int code = proc.ExitCode;
                    L("退出码解释: " + (code == -2147450721
                        ? "0x8000809F = COR_E_EXTRACTING_SINGLEFILE（单文件宿主解压失败；检查 TEMP/磁盘/安全软件）"
                        : code == 0
                            ? "0 = 可能已有实例在运行导致正常退出；请检查任务管理器是否有残留进程"
                            : code == -2147024891
                                ? "0x80070005 = E_ACCESSDENIED（拒绝访问；权限/安全软件）"
                                : "其他；请结合事件日志（第 9 节）判断"));
                }
            }
            catch (Exception ex)
            {
                L("等待/查询进程状态出错: " + ex.Message);
            }
            finally
            {
                try { proc.Dispose(); } catch { }
            }
        }

        private static void CollectEventLogs()
        {
            Section("9. 最近 7 天相关事件日志（重点：程序崩溃 / 安全策略拦截）");
            L("关键词：ClassRollCall | 课堂悬浮点名器 | 点名器 | 0x8000809f");
            ReadLog("Application", "ClassRollCall|课堂悬浮点名器|点名器|0x8000809f", 20);
            L();
            L("安全/策略拦截相关：");
            ReadLog("Microsoft-Windows-Windows Defender/Operational", "ClassRollCall|课堂悬浮点名器|点名器|1121|1122|ASR|Attack Surface|blocked|Exploit Guard", 15);
            ReadLog("Microsoft-Windows-AppLocker/EXE and DLL", "ClassRollCall|课堂悬浮点名器|点名器|8003|8004|blocked|was prevented", 15);
            ReadLog("Microsoft-Windows-AppLocker/MSI and Script", "ClassRollCall|课堂悬浮点名器|点名器|8003|8004|blocked|was prevented", 10);
            ReadLog("Microsoft-Windows-CodeIntegrity/Operational", "ClassRollCall|课堂悬浮点名器|点名器|3033|3077|blocked|signature", 15);
            L();
            L("提示：若你在 Windows 的事件查看器里直接看，请查看");
            L("  Windows 日志 -> 应用程序（Application Error / .NET Runtime / 应用程序错误）");
            L("  应用程序和服务日志 -> Microsoft -> Windows -> Windows Defender -> Operational");
            L("  应用程序和服务日志 -> Microsoft -> Windows -> AppLocker -> EXE and DLL");
            L("  应用程序和服务日志 -> Microsoft -> Windows -> CodeIntegrity -> Operational");
        }
    }
}
