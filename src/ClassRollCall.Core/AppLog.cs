namespace ClassRollCall.Core;

/// <summary>极简本地日志，用于排查真实课堂环境中的异常。</summary>
public static class AppLog
{
    private static readonly object Gate = new();
    private const long MaxSizeBytes = 2L * 1024 * 1024;

    /// <summary>日志文件路径，可在测试或特殊环境中改写；默认写入 %LOCALAPPDATA%\ClassRollCall\logs。</summary>
    public static string? LogFilePathOverride { get; set; }

    /// <summary>只保留最近 N 天的日志文件。</summary>
    public static int RetentionDays { get; set; } = 14;

    public static string CurrentLogPath => LogFilePathOverride ?? AppPaths.LogPath;

    public static void Info(string message) => Write("INFO", message);

    public static void Warn(string message) => Write("WARN", message);

    public static void Error(string message, Exception? exception = null) =>
        Write("ERROR", exception is null ? message : message + Environment.NewLine + exception);

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                var file = CurrentLogPath;
                var directory = Path.GetDirectoryName(file);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                if (File.Exists(file) && new FileInfo(file).Length > MaxSizeBytes)
                {
                    File.Delete(file);
                }

                File.AppendAllText(
                    file,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // 日志失败不能影响主流程。
        }
    }

    /// <summary>删除过期日志（启动时调用一次即可）。</summary>
    public static void PruneOldFiles()
    {
        try
        {
            var directory = Path.GetDirectoryName(CurrentLogPath);
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
            {
                return;
            }

            var cutoff = DateTime.Now.AddDays(-RetentionDays);
            foreach (var file in Directory.EnumerateFiles(directory, "*.log"))
            {
                if (File.GetLastWriteTime(file) < cutoff)
                {
                    File.Delete(file);
                }
            }
        }
        catch
        {
            // 忽略清理失败。
        }
    }
}
