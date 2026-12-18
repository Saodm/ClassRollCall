using System.IO;
using System.Text;

namespace ClassRollCall.App;

/// <summary>
/// 保底日志：当正常的 AppLog 也写不进去时（数据目录不可写、%LOCALAPPDATA% 被重定向等），
/// 退而写到这几个位置，保证现场至少留下一条可查的线索。
///
/// 排障背景：有用户反馈"双击 EXE 完全没反应"，而这类机器往往正好是
/// 用户目录或临时目录受限的环境；如果日志也写不进去，就彻底无从查起。
/// </summary>
internal static class FailsafeLog
{
    private static readonly object Gate = new();

    /// <summary>按优先级尝试的日志位置。</summary>
    private static IEnumerable<string> CandidatePaths()
    {
        // 1) EXE 所在目录（老师通常放在桌面/U盘，一般可写）
        var exeDir = Path.GetDirectoryName(Environment.ProcessPath ?? string.Empty);
        if (!string.IsNullOrEmpty(exeDir))
        {
            yield return Path.Combine(exeDir, "启动日志.txt");
        }

        // 2) %LOCALAPPDATA%
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrEmpty(localAppData))
        {
            yield return Path.Combine(localAppData, "ClassRollCall", "logs", "启动日志.txt");
        }

        // 3) 公共/用户桌面
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (!string.IsNullOrEmpty(desktop))
        {
            yield return Path.Combine(desktop, "课堂悬浮点名器-启动日志.txt");
        }

        // 4) 临时目录（最容易失败，放最后）
        var temp = Path.GetTempPath();
        if (!string.IsNullOrEmpty(temp))
        {
            yield return Path.Combine(temp, "ClassRollCall-启动日志.txt");
        }
    }

    public static void TryWrite(string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}";

        lock (Gate)
        {
            foreach (var path in CandidatePaths())
            {
                try
                {
                    var directory = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(directory))
                    {
                        Directory.CreateDirectory(directory);
                    }

                    File.AppendAllText(path, line, Encoding.UTF8);
                    return;
                }
                catch
                {
                    // 换下一个位置。
                }
            }
        }
    }

    /// <summary>
    /// 弹出错误框；若连 UI 都不可用则忽略。
    /// 用于"启动彻底失败"这种必须让用户看见的场景。
    /// </summary>
    public static void ShowFatal(string title, string message)
    {
        TryWrite("[FATAL] " + title + " :: " + message.Replace(Environment.NewLine, " | "));

        try
        {
            System.Windows.MessageBox.Show(
                message,
                title,
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);
        }
        catch
        {
            // 无法弹窗时只留日志。
        }
    }
}
