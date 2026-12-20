// 探针统一入口：--wpf 走 WPF 窗口探针，否则走控制台探针。
// 由三个探针项目共用：Net8Probe / Net10Probe / Net10NoCetProbe。
using System;

namespace ProbeCommon
{
    public static class ProbeEntry
    {
        [STAThread]
        public static int Main(string[] args)
        {
            bool wpf = false;
            foreach (string a in args)
            {
                if (string.Equals(a, "--wpf", StringComparison.OrdinalIgnoreCase)) { wpf = true; break; }
            }

            if (wpf) return ProbeWpf.WpfProbeProgram.Run(args);
            return ConsoleProbeProgram.Run(args);
        }
    }
}
