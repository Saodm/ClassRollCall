// 最小 .NET 控制台探针（无界面）。
// 只证明一件事：.NET 运行时初始化成功，Main 已经真正跑起来。
// 成功时写标记文件、稍等片刻、退出码 0。
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace ProbeCommon
{
    public static class ConsoleProbeProgram
    {
        public static int Run(string[] args)
        {
            string marker = Path.Combine(AppContext.BaseDirectory, "probe-marker.txt");
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--marker", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    marker = args[i + 1];
                    i++;
                }
            }

            try
            {
                string dir = Path.GetDirectoryName(marker);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(marker,
                    "OK\r\n" +
                    "Mode=console\r\n" +
                    "Framework=" + RuntimeInformation.FrameworkDescription + "\r\n" +
                    "Version=" + Environment.Version + "\r\n" +
                    "OS=" + RuntimeInformation.OSDescription + "\r\n" +
                    "OSVersion=" + Environment.OSVersion + "\r\n" +
                    "Arch=" + RuntimeInformation.ProcessArchitecture + "\r\n" +
                    "Time=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"));
            }
            catch { }

            try { Console.WriteLine("PROBE_CONSOLE_OK " + RuntimeInformation.FrameworkDescription); } catch { }

            Thread.Sleep(700);
            return 0;
        }
    }
}
