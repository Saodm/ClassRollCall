using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClassRollCall.Core;

/// <summary>
/// 全部可持久化设置。字段命名使用 JSON 驼峰，方便人工检查 settings.json。
/// 注意：Opacity 表示"透明度百分比"（70 = 70% 不透明 + 30% 透明通透感），
///        界面文案统一写作"不透明度 70%"，避免与"透明度"混淆。
/// </summary>
public sealed class AppSettings
{
    public const double DefaultBallSize = 50;
    public const double MinBallSize = 40;
    public const double MaxBallSize = 140;

    public const double DefaultBallOpacity = 50;
    public const double MinBallOpacity = 20;
    public const double MaxBallOpacity = 100;

    public const double DefaultBallCornerRadius = 70; // 百分比：100% = 正圆（或胶囊），0% = 直角
    public const double DefaultPanelWidth = 300;
    public const double DefaultPanelHeight = 300;
    public const double MinPanelWidth = 260;
    public const double MaxPanelWidth = 640;
    public const double MinPanelHeight = 200;
    public const double MaxPanelHeight = 620;
    public const double DefaultNameFontSize = 0; // 0 = 自动适配

    public double BallSize { get; set; } = DefaultBallSize;

    /// <summary>不透明度百分比，100 = 完全不透明，70 = 默认。</summary>
    public double BallOpacity { get; set; } = DefaultBallOpacity;

    /// <summary>边缘弧度百分比，100 = 正圆/胶囊，0 = 直角矩形。</summary>
    public double BallCornerRadius { get; set; } = DefaultBallCornerRadius;

    /// <summary>悬浮球位置（物理像素，屏幕坐标）。NaN 表示使用默认位置。</summary>
    public double BallLeft { get; set; } = double.NaN;

    public double BallTop { get; set; } = double.NaN;

    public double PanelWidth { get; set; } = DefaultPanelWidth;

    public double PanelHeight { get; set; } = DefaultPanelHeight;

    /// <summary>点名面板位置（物理像素）；NaN 表示跟随悬浮球自动定位。</summary>
    public double PanelLeft { get; set; } = double.NaN;

    public double PanelTop { get; set; } = double.NaN;

    /// <summary>姓名字体大小（像素）；0 表示按面板宽度自动适配。</summary>
    public double NameFontSize { get; set; } = DefaultNameFontSize;

    public double PanelOpacity { get; set; } = 100;

    public bool AutoStart { get; set; } = true;

    public bool ShowTrayIcon { get; set; } = true;

    public bool AnimationEnabled { get; set; } = true;

    public bool TopmostKeepAlive { get; set; } = true;

    public long CurrentClassId { get; set; }

    /// <summary>是否为首次启动（用于首次开启自启动与初始化示例班级）。</summary>
    public bool FirstRunCompleted { get; set; }

    /// <summary>示例名单是否已经写入过。写入后即置位，用户清空名单后不会再被自动填回。</summary>
    public bool DemoDataSeeded { get; set; }

    /// <summary>
    /// 已经导入过的内嵌名单指纹（见 Services/SeedData.cs）。
    /// 同一台电脑上先后运行不同班级的专用包时，用它区分"这份名单导过没有"，
    /// 避免全局开关导致新包不导入自己的名单。
    /// </summary>
    public List<string> ImportedRosterFingerprints { get; set; } = new();

    public AppSettings Clone()
    {
        var copy = (AppSettings)MemberwiseClone();
        // MemberwiseClone 是浅拷贝，集合成员会共享同一个 List，
        // 保存设置时用副本做 Clamp 就会污染调用方的指纹列表，这里必须深拷贝。
        copy.ImportedRosterFingerprints = new List<string>(ImportedRosterFingerprints);
        return copy;
    }

    public void Clamp()
    {
        BallSize = Math.Clamp(Sanitize(BallSize, DefaultBallSize), MinBallSize, MaxBallSize);
        BallOpacity = Math.Clamp(Sanitize(BallOpacity, DefaultBallOpacity), MinBallOpacity, MaxBallOpacity);
        BallCornerRadius = Math.Clamp(Sanitize(BallCornerRadius, DefaultBallCornerRadius), 0, 100);
        PanelWidth = Math.Clamp(Sanitize(PanelWidth, DefaultPanelWidth), MinPanelWidth, MaxPanelWidth);
        PanelHeight = Math.Clamp(Sanitize(PanelHeight, DefaultPanelHeight), MinPanelHeight, MaxPanelHeight);
        NameFontSize = Math.Clamp(Sanitize(NameFontSize, DefaultNameFontSize), 0, 240);
        PanelOpacity = Math.Clamp(Sanitize(PanelOpacity, 100), 40, 100);
        if (double.IsNaN(BallLeft) || double.IsInfinity(BallLeft))
        {
            BallLeft = double.NaN;
        }

        if (double.IsNaN(BallTop) || double.IsInfinity(BallTop))
        {
            BallTop = double.NaN;
        }

        if (double.IsNaN(PanelLeft) || double.IsInfinity(PanelLeft))
        {
            PanelLeft = double.NaN;
        }

        if (double.IsNaN(PanelTop) || double.IsInfinity(PanelTop))
        {
            PanelTop = double.NaN;
        }
    }

    public void ClearPanelPosition()
    {
        PanelLeft = double.NaN;
        PanelTop = double.NaN;
    }

    public void ResetBallAppearance()
    {
        BallSize = DefaultBallSize;
        BallOpacity = DefaultBallOpacity;
        BallCornerRadius = DefaultBallCornerRadius;
    }

    public void ResetPanelSize()
    {
        PanelWidth = DefaultPanelWidth;
        PanelHeight = DefaultPanelHeight;
        NameFontSize = DefaultNameFontSize;
        PanelOpacity = 100;
    }

    private static double Sanitize(double value, double fallback) =>
        double.IsNaN(value) || double.IsInfinity(value) ? fallback : value;
}

/// <summary>settings.json 的读写。</summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    public SettingsStore(string? filePath = null) => FilePath = filePath ?? AppPaths.SettingsPath;

    public string FilePath { get; }

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return new AppSettings();
            }

            var json = File.ReadAllText(FilePath);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            settings.Clamp();
            return settings;
        }
        catch (Exception ex)
        {
            AppLog.Error("读取设置失败，将使用默认设置。", ex);
            TryBackupBrokenFile();
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        try
        {
            // 写入前先规范化为合法范围，但不在调用方对象上留下副作用（先转成副本）。
            var snapshot = settings.Clone();
            snapshot.Clamp();

            var directory = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var json = JsonSerializer.Serialize(snapshot, JsonOptions);
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, FilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            AppLog.Error("保存设置失败。", ex);
        }
    }

    private void TryBackupBrokenFile()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                File.Copy(FilePath, FilePath + ".broken", overwrite: true);
            }
        }
        catch
        {
            // 忽略备份失败。
        }
    }
}
