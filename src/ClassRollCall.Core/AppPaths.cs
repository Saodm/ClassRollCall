namespace ClassRollCall.Core;

/// <summary>
/// 应用所有持久化文件的统一位置。
/// 数据统一放在 %LOCALAPPDATA%\ClassRollCall 下，与 EXE 所在目录分离，
/// 这样程序被移动、复制或放在只读目录时都不会丢失数据。
/// </summary>
public static class AppPaths
{
    public const string FolderName = "ClassRollCall";

    /// <summary>
    /// 数据根目录覆盖值。由 App 层在启动时解析可用位置后写入；
    /// 为 null 时使用标准的 %LOCALAPPDATA%\ClassRollCall。
    /// </summary>
    public static string? DataDirectoryOverride { get; set; }

    public static string LocalAppDataDirectory =>
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    public static string DataDirectory =>
        DataDirectoryOverride ?? Path.Combine(LocalAppDataDirectory, FolderName);

    public static string DatabasePath => Path.Combine(DataDirectory, "classrollcall.db");

    public static string SettingsPath => Path.Combine(DataDirectory, "settings.json");

    public static string LogDirectory => Path.Combine(DataDirectory, "logs");

    public static string LogPath => Path.Combine(LogDirectory, "app.log");

    public static string ExportDirectory => Path.Combine(DataDirectory, "exports");

    public static void EnsureDirectories()
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(LogDirectory);
    }
}
