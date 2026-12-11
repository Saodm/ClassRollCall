using Microsoft.Win32;

namespace ClassRollCall.Core;

public sealed record AutoStartState(bool Enabled, string? Command, string? Issue);

/// <summary>
/// 开机自启动：写入当前用户注册表 Run 项，无需管理员权限。
/// 每次启动会把真实 EXE 路径同步进去，因此用户移动程序后自启动路径自动修正。
/// </summary>
public sealed class AutoStartService
{
    public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ValueName = "ClassRollCall";

    /// <summary>由 Program 在启动时注入（单文件发布下 Environment.ProcessPath 指向真实 EXE）。</summary>
    public static string? ExecutablePathOverride { get; set; }

    public AutoStartState GetState()
    {
        var exe = GetExecutablePath();
        if (string.IsNullOrEmpty(exe))
        {
            return new AutoStartState(false, null, "无法确定当前 EXE 路径。");
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            var value = key?.GetValue(ValueName) as string;
            return new AutoStartState(!string.IsNullOrWhiteSpace(value), value, null);
        }
        catch (Exception ex)
        {
            AppLog.Warn("读取自启动注册表失败：" + ex.Message);
            return new AutoStartState(false, null, ex.Message);
        }
    }

    /// <summary>开启自启动（会先写入真实 EXE 路径）。</summary>
    public bool Enable(out string? error)
    {
        error = null;
        var exe = GetExecutablePath();
        if (string.IsNullOrEmpty(exe))
        {
            error = "无法确定当前 EXE 路径，自启动设置失败。";
            return false;
        }

        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true)
                            ?? throw new InvalidOperationException("无法打开注册表 Run 项。");
            key.SetValue(ValueName, BuildCommand(exe), RegistryValueKind.String);
            return true;
        }
        catch (Exception ex)
        {
            error = "写入自启动注册表失败：" + ex.Message;
            AppLog.Warn(error);
            return false;
        }
    }

    public bool Disable(out string? error)
    {
        error = null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (key?.GetValue(ValueName) is not null)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }

            return true;
        }
        catch (Exception ex)
        {
            error = "删除自启动注册表失败：" + ex.Message;
            AppLog.Warn(error);
            return false;
        }
    }

    public bool SetEnabled(bool enabled, out string? error) =>
        enabled ? Enable(out error) : Disable(out error);

    /// <summary>把注册表里的路径修正为当前真实 EXE 路径（程序被移动后依然能自启动）。</summary>
    public bool Sync(out string? error)
    {
        error = null;
        var state = GetState();
        if (!state.Enabled)
        {
            return true;
        }

        var exe = GetExecutablePath();
        if (string.IsNullOrEmpty(exe))
        {
            error = "无法确定当前 EXE 路径。";
            return false;
        }

        var expected = BuildCommand(exe);
        if (string.Equals(state.Command?.Trim(), expected.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return Enable(out error);
    }

    public static string GetExecutablePath()
    {
        // 单文件发布时 Assembly.Location 永远是空串，因此优先用 ProcessPath / 命令行参数。
        var candidates = new[]
        {
            ExecutablePathOverride,
            Environment.ProcessPath,
            Environment.GetCommandLineArgs().FirstOrDefault(),
            AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar) is { Length: > 0 } baseDir
                ? Path.Combine(baseDir, "ClassRollCall.exe")
                : null,
        };

        foreach (var candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            var path = candidate.Trim('"');
            // 单文件应用会解压到临时目录运行，AppContext.BaseDirectory 指向的是临时目录，
            // 因此只接受确实存在的 .exe 文件。
            if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path))
            {
                return Path.GetFullPath(path);
            }
        }

        return string.Empty;
    }

    private static string BuildCommand(string exePath) => $"\"{exePath}\"";
}
