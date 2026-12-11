namespace ClassRollCall.Core;

/// <summary>
/// 应用所有持久化文件的统一位置。
/// 数据统一放在 %LOCALAPPDATA%\ClassRollCall 下，与 EXE 所在目录分离，
/// 这样程序被移动、复制或放在只读目录时都不会丢失数据。
/// </summary>
public static class AppPaths
{
    public const string FolderName = "ClassRollCall";

    public static string LocalAppDataDirectory =>
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    public static string DataDirectory => Path.Combine(LocalAppDataDirectory, FolderName);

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
