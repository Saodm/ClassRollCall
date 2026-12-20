// 课堂悬浮点名器 - .NET 运行时探针测试器（.NET Framework 4.8，学校电脑可运行）
// 编译：
//   %WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:winexe /codepage:65001 ^
//     /out:探针测试器.exe /r:System.dll /r:System.Core.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll ^
//     探针测试器-源码.cs
// 用法：
//   探针测试器.exe                     界面模式
//   探针测试器.exe --auto [报告路径]   无界面自动测一遍，写报告并退出
//
// 它依次运行同目录下的探针 exe（控制台 + WPF 窗口 + 软件渲染），
// 记录退出码、标记文件、是否真出窗口，并给出结论。不会改动任何数据。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("课堂悬浮点名器 - .NET 运行时探针测试器")]
[assembly: System.Reflection.AssemblyDescription("分层定位 .NET 运行时能否启动、能否显示 WPF 窗口，区分 CET 问题")]
[assembly: System.Reflection.AssemblyProduct("课堂悬浮点名器")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.0.0")]

namespace RollCallProbeTest
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            bool auto = false;
            string outPath = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--auto", StringComparison.OrdinalIgnoreCase)) auto = true;
                else if (!args[i].StartsWith("-") && !args[i].StartsWith("/")) outPath = args[i];
            }

            if (auto)
            {
                try
                {
                    string report = Runner.Collect(null);
                    if (string.IsNullOrEmpty(outPath))
                        outPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "探针测试结果.txt");
                    File.WriteAllText(outPath, report, new UTF8Encoding(true));
                    return 0;
                }
                catch (Exception ex)
                {
                    try
                    {
                        File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "探针测试-错误.txt"),
                            ex.ToString(), new UTF8Encoding(true));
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
        private readonly TextBox _box;
        private readonly Button _btnRun;
        private readonly Button _btnSave;
        private readonly Button _btnFolder;
        private readonly Label _status;
        private Thread _worker;
        private string _report = string.Empty;
        private string _lastFile = string.Empty;
        private volatile bool _running;
        private volatile bool _closing;

        public MainForm()
        {
            Text = "课堂悬浮点名器 - .NET 运行时探针测试器";
            Width = 1120;
            Height = 800;
            MinimumSize = new Size(840, 540);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9F);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 58;

            _box = new TextBox();
            _box.Multiline = true;
            _box.ReadOnly = true;
            _box.ScrollBars = ScrollBars.Both;
            _box.WordWrap = false;
            _box.Font = new Font("Consolas", 9.5F);
            _box.Dock = DockStyle.Fill;
            _box.BackColor = Color.White;

            _btnRun = new Button();
            _btnRun.Text = "重新测试";
            _btnRun.Width = 96;
            _btnRun.Height = 30;
            _btnRun.Location = new Point(12, 13);
            _btnRun.Click += delegate { StartTest(); };

            _btnSave = new Button();
            _btnSave.Text = "另存结果...";
            _btnSave.Width = 110;
            _btnSave.Height = 30;
            _btnSave.Location = new Point(116, 13);
            _btnSave.Click += delegate { SaveAs(); };

            _btnFolder = new Button();
            _btnFolder.Text = "打开结果所在文件夹";
            _btnFolder.Width = 160;
            _btnFolder.Height = 30;
            _btnFolder.Location = new Point(234, 13);
            _btnFolder.Click += delegate
            {
                try
                {
                    string dir = !string.IsNullOrEmpty(_lastFile) ? Path.GetDirectoryName(_lastFile) : AppDomain.CurrentDomain.BaseDirectory;
                    Process.Start("explorer.exe", "\"" + dir + "\"");
                }
                catch { }
            };

            _status = new Label();
            _status.AutoSize = false;
            _status.Location = new Point(410, 2);
            _status.Size = new Size(690, 54);
            _status.TextAlign = ContentAlignment.MiddleLeft;
            _status.Text = "准备测试...";

            bottom.Controls.Add(_btnRun);
            bottom.Controls.Add(_btnSave);
            bottom.Controls.Add(_btnFolder);
            bottom.Controls.Add(_status);

            Controls.Add(_box);
            Controls.Add(bottom);

            Shown += delegate { StartTest(); };
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                _closing = true;
                try { if (_worker != null && _worker.IsAlive) Runner.KillActiveProcess(); } catch { }
            };
        }

        private void StartTest()
        {
            if (_running) return;
            _running = true;
            _report = string.Empty;
            _box.Text = string.Empty;
            _btnRun.Enabled = false;
            _btnSave.Enabled = false;
            _status.Text = "正在测试（约 1~2 分钟，会依次启动几个探针 exe，请稍候，不要关闭窗口）...";

            Thread t = new Thread(delegate()
            {
                try
                {
                    string report = Runner.Collect(delegate(string line) { Append(line); });
                    _report = report;
                    string saved = Runner.SaveReport(report, AppDomain.CurrentDomain.BaseDirectory);
                    _lastFile = saved;
                    Append("");
                    Append("【结果已自动保存】" + saved);
                    SetStatus("测试完成。结果已保存：" + saved);
                }
                catch (Exception ex)
                {
                    Append("测试过程出错：" + ex);
                    SetStatus("测试出错：" + ex.Message);
                }
                finally
                {
                    _running = false;
                    EnableRun();
                }
            });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.STA);
            _worker = t;
            t.Start();
        }

        private void EnableRun()
        {
            try
            {
                if (_closing || IsDisposed) return;
                if (InvokeRequired) { BeginInvoke(new Action(EnableRun)); return; }
                _btnRun.Enabled = true;
                _btnSave.Enabled = _report.Length > 0;
            }
            catch { }
        }

        private void SetStatus(string text)
        {
            try
            {
                if (_closing || IsDisposed) return;
                if (InvokeRequired) { BeginInvoke(new Action<string>(SetStatus), text); return; }
                _status.Text = text;
            }
            catch { }
        }

        private void Append(string line)
        {
            try
            {
                if (_closing || IsDisposed) return;
                if (InvokeRequired) { BeginInvoke(new Action<string>(Append), line); return; }
                _box.AppendText(line + Environment.NewLine);
                _box.SelectionStart = _box.TextLength;
                _box.ScrollToCaret();
            }
            catch { }
        }

        private void SaveAs()
        {
            if (_report.Length == 0) return;
            SaveFileDialog d = new SaveFileDialog();
            d.Filter = "文本文件 (*.txt)|*.txt|所有文件 (*.*)|*.*";
            d.FileName = "探针测试结果-" + Environment.MachineName + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt";
            d.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (d.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                File.WriteAllText(d.FileName, _report, new UTF8Encoding(true));
                _lastFile = d.FileName;
                MessageBox.Show(this, "已保存：\r\n" + d.FileName, "保存成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "保存失败：" + ex.Message, "保存失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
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
                    list.Add("标题=\"" + title + "\" 窗口类=" + cls);
                }
                return true;
            }, IntPtr.Zero);
            return list;
        }
    }

    internal sealed class ProbeInfo
    {
        public string Label;
        public string Kind; // "console" / "wpf" / "wpf-software"
        public string Path;
    }

    internal static class Runner
    {
        private static readonly StringBuilder Sb = new StringBuilder();
        private static Action<string> _sink;
        private static Process _active;
        private static readonly object Gate = new object();

        private static void L(string text)
        {
            Sb.AppendLine(text);
            Action<string> s = _sink;
            if (s != null) { try { s(text); } catch { } }
        }

        private static void L() { L(""); }

        public static void KillActiveProcess()
        {
            lock (Gate) { try { if (_active != null && !_active.HasExited) _active.Kill(); } catch { } }
        }

        public static string SaveReport(string report, string baseDir)
        {
            try
            {
                string p = Path.Combine(baseDir, "探针测试结果.txt");
                File.WriteAllText(p, report, new UTF8Encoding(true));
                return p;
            }
            catch
            {
                string p2 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    "探针测试结果-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt");
                File.WriteAllText(p2, report, new UTF8Encoding(true));
                return p2;
            }
        }

        private static List<ProbeInfo> Discover(string baseDir)
        {
            List<ProbeInfo> list = new List<ProbeInfo>();
            Add(list, "探针 A：.NET 8 控制台", "console", Path.Combine(baseDir, "探针-net8.exe"));
            Add(list, "探针 B：.NET 8 WPF 窗口", "wpf", Path.Combine(baseDir, "探针-net8.exe"));
            Add(list, "探针 C：.NET 8 WPF 窗口（强制软件渲染）", "wpf-software", Path.Combine(baseDir, "探针-net8.exe"));
            Add(list, "探针 D：.NET 10 控制台（默认/CET 开启）", "console", Path.Combine(baseDir, "探针-net10.exe"));
            Add(list, "探针 E：.NET 10 WPF 窗口（默认/CET 开启）", "wpf", Path.Combine(baseDir, "探针-net10.exe"));
            Add(list, "探针 F：.NET 10 控制台（关闭 CET 标记）", "console", Path.Combine(baseDir, "探针-net10-关CET.exe"));
            Add(list, "探针 G：.NET 10 WPF 窗口（关闭 CET 标记）", "wpf", Path.Combine(baseDir, "探针-net10-关CET.exe"));
            return list;
        }

        private static void Add(List<ProbeInfo> list, string label, string kind, string path)
        {
            if (!File.Exists(path)) return;
            ProbeInfo p = new ProbeInfo();
            p.Label = label;
            p.Kind = kind;
            p.Path = path;
            list.Add(p);
        }

        public static string Collect(Action<string> sink)
        {
            _sink = sink;
            Sb.Length = 0;
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string probeDir = Path.Combine(baseDir, "探针");

            L("课堂悬浮点名器 - .NET 运行时探针测试结果");
            L("生成时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            L("计算机名: " + Environment.MachineName + " ; 用户: " + Environment.UserName);
            L("系统: " + Environment.OSVersion.VersionString + " ; 64位=" + Environment.Is64BitOperatingSystem);
            L("运行时: " + RuntimeInformation.FrameworkDescription);
            L("测试工具: " + Application.ExecutablePath);
            L("工具所在目录: " + baseDir);
            L("说明: 本工具依次启动几个最小探针 exe（不写任何班级数据），观察能否初始化运行时、");
            L("      能否显示 WPF 窗口，从而判断 school 电脑上 .NET 8 / .NET 10 各层的状态。");
            L();

            L("============================================================");
            L(" 0. 测试前状态");
            L("============================================================");
            L("TEMP = " + Environment.GetEnvironmentVariable("TEMP"));
            L("TMP  = " + Environment.GetEnvironmentVariable("TMP"));
            L("Path.GetTempPath() = " + Path.GetTempPath());
            L("DOTNET_BUNDLE_EXTRACT_BASE_DIR = " + (Environment.GetEnvironmentVariable("DOTNET_BUNDLE_EXTRACT_BASE_DIR") ?? "(未设置)"));
            L("TEMP 可写测试: " + (ProbeWritable(Path.GetTempPath()) ? "可写" : "不可写/不存在"));
            L("探针目录: " + probeDir + " (存在=" + Directory.Exists(probeDir) + ")");
            L();
            L("--- 系统 CPU / OS 构建（CET 判断参考）---");
            L("  OS: " + ReadReg(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductName") + " | DisplayVersion=" +
              ReadReg(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion") + " | Build=" +
              ReadReg(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild") + "." +
              ReadReg(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "UBR"));
            L("  CPU: " + ReadCpuName());
            L("  (CET 硬件要求：Intel 11 代及以上 / AMD Zen3 及以上；OS 需 Win10 19041.622+ 且装上对应补丁)");
            L();
            L("--- 同目录探针文件 ---");
            if (!Directory.Exists(probeDir))
            {
                L("找不到 探针 文件夹：" + probeDir);
                L("请确认解压后「探针测试器.exe」旁边有「探针」子文件夹。");
                L();
                L("报告结束。");
                return Sb.ToString();
            }
            string[] files = Directory.GetFiles(probeDir, "*.exe");
            foreach (string f in files)
            {
                FileInfo fi = new FileInfo(f);
                L("  " + fi.Name + " ; " + fi.Length + " 字节 ; 修改=" + fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss"));
            }
            L();

            List<ProbeInfo> probes = Discover(probeDir);
            if (probes.Count == 0)
            {
                L("探针目录里没有找到 探针-net8.exe / 探针-net10.exe / 探针-net10-关CET.exe。");
                L("请重新完整解压测试包，不要只拿「探针测试器.exe」。");
                L();
                L("报告结束。");
                return Sb.ToString();
            }

            L("============================================================");
            L(" 1. 逐个运行探针");
            L("============================================================");
            Dictionary<string, string> verdicts = new Dictionary<string, string>(StringComparer.Ordinal);
            int idx = 0;
            foreach (ProbeInfo p in probes)
            {
                idx++;
                L();
                L("------------------------------------------------------------");
                L(" [" + idx + "/" + probes.Count + "] " + p.Label);
                L("------------------------------------------------------------");
                string verdict;
                RunOne(p, out verdict);
                verdicts[p.Label] = verdict;
                L("本项判定: " + verdict);
            }

            L();
            L("============================================================");
            L(" 2. 结论摘要（自动判定；请连同报告全文一起发回）");
            L("============================================================");
            foreach (string s in summaryPairs(probes, verdicts)) L("· " + s);
            L();
            L("--- 自动结论 ---");
            foreach (string s in Judge(verdicts)) L(s);
            L();
            L("报告结束。");
            return Sb.ToString();
        }

        private static IEnumerable<string> summaryPairs(List<ProbeInfo> probes, Dictionary<string, string> verdicts)
        {
            foreach (ProbeInfo p in probes)
            {
                string v;
                yield return p.Label + " => " + (verdicts.TryGetValue(p.Label, out v) ? v : "未运行");
            }
        }

        /// <summary>根据 A~G 的实际结果，给出分层结论与下一步建议。</summary>
        private static IEnumerable<string> Judge(Dictionary<string, string> v)
        {
            // 探针标签
            string A = "探针 A：.NET 8 控制台";
            string B = "探针 B：.NET 8 WPF 窗口";
            string C = "探针 C：.NET 8 WPF 窗口（强制软件渲染）";
            string D = "探针 D：.NET 10 控制台（默认/CET 开启）";
            string E = "探针 E：.NET 10 WPF 窗口（默认/CET 开启）";
            string F = "探针 F：.NET 10 控制台（关闭 CET 标记）";
            string G = "探针 G：.NET 10 WPF 窗口（关闭 CET 标记）";

            Action<string> say = delegate(string s) { }; // 占位
            List<string> lines = new List<string>();

            string a = Get(v, A), b = Get(v, B), c = Get(v, C), d = Get(v, D), e = Get(v, E), f = Get(v, F), g = Get(v, G);
            bool aOk = IsOk(a), bOk = IsOk(b), cOk = IsOk(c), dOk = IsOk(d), eOk = IsOk(e), fOk = IsOk(f), gOk = IsOk(g);
            bool aCet = HasCet(a), bCet = HasCet(b), dCet = HasCet(d), eCet = HasCet(e), fCet = HasCet(f), gCet = HasCet(g);

            // 1) CET 直接证据
            if (aCet || bCet || dCet || eCet || fCet || gCet)
            {
                lines.Add("1) 探针/事件日志中直接出现 CET 不支持提示 → 根因确认是 CET 兼容问题（Win10 补丁过旧 + .NET 9+ 默认启用 CET）。");
                lines.Add("   处理：① 给 Windows 打满补丁/升 22H2 更新；② 或继续用 .NET 8 构建；③ 或给 .NET 10 构建加 <CETCompat>false</CETCompat>。");
            }
            // 2) net10 默认崩、关CET 过
            else if ((dOk == false || eOk == false) && (fOk || gOk))
            {
                lines.Add("2) 对照结果：.NET 10 默认（D/E）失败，关闭 CET 标记的 .NET 10（F/G）成功 → 基本可确认是 CET 兼容问题。");
                lines.Add("   处理：给 Windows 打满更新，或给程序加 <CETCompat>false</CETCompat> 重新发布，或继续用 .NET 8 版本。");
            }
            // 3) net8 层
            else if (!aOk)
            {
                lines.Add("3) .NET 8 控制台探针 A 都起不来（" + a + "）→ .NET 8 运行时初始化阶段就失败，不是 CET 能解释的（.NET 8 不启用 CET）。");
                lines.Add("   下一步：看本报告“事件日志”里 .NET Runtime 1023 / Application Error 1000 的原文；");
                lines.Add("   若事件日志写 0x80131506 且带 CET 字样 → 仍按 CET 处理；");
                lines.Add("   否则用 Process Monitor（ProcMon）过滤探针进程名抓一次启动，看哪个模块把它干掉（安全软件/驱动/策略）。");
            }
            else if (!bOk)
            {
                lines.Add("4) .NET 8 控制台 A 能过，但 WPF 窗口 B 起不来（" + b + "）→ .NET 运行时能初始化，卡在 WPF/图形层。");
                if (!cOk)
                    lines.Add("   连强制软件渲染 C 也失败（" + c + "）→ 更像图形设备/显卡驱动/远程会话限制，也可能是 WPF 组件被安全软件拦。");
                else
                    lines.Add("   但强制软件渲染 C 能过（" + c + "）→ 硬件加速这条路径有问题：显卡驱动/远程桌面/虚拟机显卡。");
                lines.Add("   下一步：看 B/C 那段的事件日志原文；把显卡型号、是否远程桌面/一体机自带显卡写进反馈。");
            }
            else
            {
                lines.Add("5) A、B 都能过 → 这台电脑的 .NET 8 运行时和 WPF 窗口都正常。");
                if (dOk && eOk) lines.Add("   而且 .NET 10 探针也正常 → 这台机器上探针层面没复现问题，问题可能只出现在主程序本身（或其启动路径/单文件解压/单实例/权限）。");
                else lines.Add("   但 .NET 10 默认探针失败 → 说明 .NET 8 能绕过该问题，继续用 .NET 8 构建即可。");
            }

            lines.Add("");
            lines.Add("备注：本工具无法替学校电脑装 .NET 10 运行时；若探针-net10 报“缺少 .NET 运行时/找不到运行时”，表示这台电脑没装 .NET 10，此时只看 A/B/C（.NET 8）的结论即可。");
            return lines;
        }

        private static string Get(Dictionary<string, string> v, string key)
        {
            string x;
            return v.TryGetValue(key, out x) ? x : "";
        }

        private static bool IsOk(string verdict)
        {
            return !string.IsNullOrEmpty(verdict) && verdict.StartsWith("能运行", StringComparison.Ordinal);
        }

        private static bool HasCet(string verdict)
        {
            return !string.IsNullOrEmpty(verdict) && verdict.IndexOf("CET", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string _cachedExtractionBase;

        private static void RunOne(ProbeInfo p, out string verdict)
        {
            bool retryable;
            RunCore(p, _cachedExtractionBase, out verdict, out retryable);
            if (!retryable) return;

            string baseDir = _cachedExtractionBase ?? ChooseExtractionBase(p.Path);
            if (baseDir == null)
            {
                L(">>> 单文件解压失败（多半是 TEMP 受限），但找不到可写的替代解压目录。");
                return;
            }
            _cachedExtractionBase = baseDir;
            L();
            L(">>> 单文件默认解压失败（退出码 0x8000809F/0x800080A0，无 marker）。");
            L(">>> 自动改用可写解压目录重试（只给这次启动设 DOTNET_BUNDLE_EXTRACT_BASE_DIR）：" + baseDir);
            string verdict2;
            bool retry2;
            RunCore(p, baseDir, out verdict2, out retry2);
            verdict = verdict2;
        }

        /// <summary>当前目录不可写时，挑一个可写的解压基目录。</summary>
        private static string ChooseExtractionBase(string exePath)
        {
            List<string> candidates = new List<string>();
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrEmpty(local)) candidates.Add(Path.Combine(local, "ClassRollCallProbeBundle"));
            string exeDir = Path.GetDirectoryName(exePath);
            if (!string.IsNullOrEmpty(exeDir)) candidates.Add(Path.Combine(exeDir, "ClassRollCallProbeBundle"));
            string temp = Path.GetTempPath();
            if (!string.IsNullOrEmpty(temp)) candidates.Add(Path.Combine(temp, "ClassRollCallProbeBundle"));
            foreach (string c in candidates)
            {
                try
                {
                    Directory.CreateDirectory(c);
                    string probe = Path.Combine(c, ".write-test-" + Process.GetCurrentProcess().Id);
                    File.WriteAllText(probe, "ok");
                    File.Delete(probe);
                    return c;
                }
                catch { }
            }
            return null;
        }

        private static void RunCore(ProbeInfo p, string extractionBase, out string verdict, out bool retryable)
        {
            verdict = "未判定";
            retryable = false;
            string markerDir = Path.Combine(Path.GetTempPath(), "ClassRollCallProbe-" + Process.GetCurrentProcess().Id);
            string marker = Path.Combine(markerDir, Path.GetFileNameWithoutExtension(p.Path) + "-" + p.Kind + "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".txt");
            try
            {
                Directory.CreateDirectory(markerDir);
                foreach (string f in Directory.GetFiles(markerDir, "*.txt*"))
                {
                    try { File.Delete(f); } catch { }
                }
            }
            catch { }

            List<string> arguments = new List<string>();
            arguments.Add("--marker");
            arguments.Add(marker);
            if (p.Kind == "wpf" || p.Kind == "wpf-software") arguments.Add("--wpf");
            if (p.Kind == "wpf-software") arguments.Add("--software");

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = p.Path;
            psi.WorkingDirectory = Path.GetDirectoryName(p.Path);
            psi.UseShellExecute = false;
            if (!string.IsNullOrEmpty(extractionBase))
                psi.EnvironmentVariables["DOTNET_BUNDLE_EXTRACT_BASE_DIR"] = extractionBase;
            foreach (string a in arguments)
            {
                if (psi.Arguments.Length > 0) psi.Arguments += " ";
                psi.Arguments += "\"" + a + "\"";
            }

            L("程序: " + p.Path);
            if (!string.IsNullOrEmpty(extractionBase)) L("DOTNET_BUNDLE_EXTRACT_BASE_DIR = " + extractionBase);
            L("参数: " + psi.Arguments);

            DateTime started = DateTime.Now;
            Process proc = null;
            try
            {
                proc = Process.Start(psi);
            }
            catch (Exception ex)
            {
                L("Process.Start 抛出异常（进程未创建）：" + ex.GetType().Name + ": " + ex.Message + " HResult=0x" + ex.HResult.ToString("X8"));
                verdict = "进程创建失败（" + ex.GetType().Name + "）";
                return;
            }
            if (proc == null)
            {
                L("Process.Start 返回 null（进程未创建）。");
                verdict = "进程创建失败（null）";
                return;
            }
            lock (Gate) { _active = proc; }
            L("已创建进程: PID=" + proc.Id + " ; 启动时刻=" + started.ToString("HH:mm:ss.fff"));

            Stopwatch sw = Stopwatch.StartNew();
            DateTime firstVisible = DateTime.MinValue;
            bool sawVisible = false;
            bool exited = false;
            List<string> wins = new List<string>();
            int maxMs = (p.Kind == "console") ? 6000 : 15000;
            while (sw.ElapsedMilliseconds < maxMs)
            {
                try
                {
                    if (proc.HasExited) { exited = true; break; }
                    if (proc.MainWindowHandle != IntPtr.Zero)
                    {
                        List<string> cur = WindowProbe.ListVisibleWindows(proc.Id);
                        if (cur.Count > 0 && !sawVisible)
                        {
                            sawVisible = true;
                            firstVisible = DateTime.Now;
                            L("  [" + Math.Round(sw.Elapsed.TotalSeconds, 1) + " 秒] 首次看到可见窗口：");
                            foreach (string w in cur) L("      " + w);
                        }
                        if (sawVisible) wins = cur;
                    }
                }
                catch (Exception ex) { L("  读取进程状态出错: " + ex.Message); }
                Thread.Sleep(150);
            }
            sw.Stop();

            if (!exited)
            {
                try { exited = proc.HasExited; } catch { }
            }

            if (exited)
            {
                try
                {
                    int code = proc.ExitCode;
                    L("结果: 进程已退出。存活约 " + Math.Round(sw.Elapsed.TotalSeconds, 2) + " 秒 ; 退出码=" + code + " (0x" + code.ToString("X8") + ")");
                    if (code == 0) verdict = "能运行（退出码 0）";
                    else if (code == -2146233082) verdict = "运行时初始化/执行失败：0x80131506 (COR_E_EXECUTIONENGINE)";
                    else if (code == -2147450721) { verdict = "单文件解压失败：0x8000809F"; retryable = (extractionBase == null); }
                    else if (code == -2147450720) { verdict = "单文件解压失败：0x800080A0"; retryable = (extractionBase == null); }
                    else if (code == -2147450749) verdict = "缺少 .NET 运行时：0x80008083";
                    else verdict = "失败：退出码 0x" + code.ToString("X8");
                    if (code == 0 && !sawVisible)
                    {
                        // 控制台探针不需要窗口；WPF 探针若退出码 0 但没看到窗口也可能是启动/渲染很快结束
                        if (p.Kind != "console")
                            verdict = "退出码 0 但没抓到可见窗口（可能窗口一闪而过或根本没显示）";
                    }
                }
                catch (Exception ex)
                {
                    L("结果: 已退出，读取退出码失败：" + ex.Message);
                    verdict = "已退出（退出码未知）";
                }
            }
            else
            {
                if (sawVisible) verdict = "能启动，已看到窗口";
                else verdict = "进程存活但未看到窗口（可能卡住或无界面）";
                try { proc.Kill(); proc.WaitForExit(5000); } catch { }
            }
            lock (Gate) { _active = null; }

            L("--- 标记文件 ---");
            string[] markers = new string[] { marker, marker + ".window", marker + ".rendered", marker + ".error" };
            foreach (string f in markers)
            {
                if (File.Exists(f))
                {
                    L("  " + Path.GetFileName(f) + ":");
                    string txt = "";
                    try { txt = File.ReadAllText(f, Encoding.UTF8); } catch { }
                    foreach (string line in txt.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                        L("      " + line);
                }
            }
            if (!File.Exists(marker))
                L("  （没有 marker：说明连 .NET 运行时初始化都没走完，或 --marker 参数没传进去）");

            L("--- 本次探针运行期间新增的 Windows 应用程序事件日志 ---");
            List<string> events = NewAppEvents(started);
            if (events.Count == 0)
            {
                L("  （没有查到与本次探针相关的新事件）");
            }
            else
            {
                foreach (string ev in events) L("  " + ev);
                foreach (string ev in events)
                {
                    if (ev.IndexOf("fully support CET", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        L("  ★ 事件日志出现 “Your Windows doesn't fully support CET” —— 直接证实是 CET 兼容问题。");
                        verdict += "；事件日志出现 CET 提示";
                        break;
                    }
                }
            }

            try { Directory.Delete(markerDir, true); } catch { }
        }

        /// <summary>本次探针运行期间新增的 Application 事件（来源 .NET Runtime / Application Error）。</summary>
        private static List<string> NewAppEvents(DateTime since)
        {
            List<string> result = new List<string>();
            try
            {
                EventLog log = new EventLog("Application");
                int n = log.Entries.Count;
                int scanned = 0;
                for (int i = n - 1; i >= 0 && scanned < 120; i--, scanned++)
                {
                    EventLogEntry e = log.Entries[i];
                    if (e.TimeGenerated < since.AddSeconds(-1)) break;
                    string msg = e.Message ?? "";
                    if (msg.IndexOf("探针", StringComparison.Ordinal) >= 0 ||
                        msg.IndexOf("Probe", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        e.Source.IndexOf(".NET Runtime", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        e.Source.IndexOf("Application Error", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        string flat = msg.Replace("\r\n", " ").Replace("\n", " ").Replace("\r", " ");
                        if (flat.Length > 900) flat = flat.Substring(0, 900) + " …";
                        result.Add("[" + e.TimeGenerated.ToString("HH:mm:ss") + "] 来源=" + e.Source +
                                   " ID=" + e.InstanceId + " 级别=" + e.EntryType + " :: " + flat);
                    }
                }
                log.Close();
            }
            catch (Exception ex)
            {
                result.Add("(读取 Application 事件日志失败: " + ex.Message + ")");
            }
            result.Reverse();
            return result;
        }

        private static string ReadReg(string path, string name)
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(path, false))
                {
                    if (k == null) return "(无)";
                    object v = k.GetValue(name);
                    return v == null ? "(无)" : Convert.ToString(v);
                }
            }
            catch { return "(读取失败)"; }
        }

        private static string ReadCpuName()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", false))
                {
                    if (k == null) return "(无)";
                    object v = k.GetValue("ProcessorNameString");
                    return v == null ? "(无)" : Convert.ToString(v).Trim();
                }
            }
            catch { return "(读取失败)"; }
        }

        private static bool ProbeWritable(string dir)
        {
            try
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;
                string p = Path.Combine(dir, ".probe-write-" + Guid.NewGuid().ToString("N") + ".tmp");
                File.WriteAllText(p, "ok");
                File.Delete(p);
                return true;
            }
            catch { return false; }
        }
    }
}
