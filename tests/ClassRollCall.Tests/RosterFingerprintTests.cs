using ClassRollCall.Core;

namespace ClassRollCall.Tests;

/// <summary>
/// 回归测试：同机先后运行不同名单的专用包时，后一个包必须能导入自己的名单。
///
/// 曾经的 bug：SeedData 用一个全局布尔 DemoDataSeeded 表示"名单已导入"，
/// 于是先跑过 9 班包的机器再跑 11 班包时，11 班的名单不会导入，
/// 用户打开面板看到的还是 9 班。修复方案是记录"名单指纹"。
///
/// 这里直接验证设置模型的指纹集合行为（App 层的 SeedData 依赖它）。
/// </summary>
public class RosterFingerprintTests
{
    [Fact]
    public void ImportedRosterFingerprints_DefaultsToEmptyList()
    {
        var settings = new AppSettings();

        Assert.NotNull(settings.ImportedRosterFingerprints);
        Assert.Empty(settings.ImportedRosterFingerprints);
    }

    [Fact]
    public void ImportedRosterFingerprints_SurvivesSaveAndLoad()
    {
        using var temp = new TempDirectory();
        var store = new SettingsStore(temp.Combine("settings.json"));
        var settings = new AppSettings();
        settings.ImportedRosterFingerprints.Add("AAAA");
        settings.ImportedRosterFingerprints.Add("BBBB");

        store.Save(settings);
        var loaded = store.Load();

        Assert.Equal(new[] { "AAAA", "BBBB" }, loaded.ImportedRosterFingerprints);
    }

    [Fact]
    public void ImportedRosterFingerprints_DistinguishesTwoDifferentRosters()
    {
        // 模拟：先导入 9 班那份，再换 11 班那份 —— 第二个指纹不在集合里，应判定为"未导入"。
        var settings = new AppSettings();
        settings.ImportedRosterFingerprints.Add("ROSTER_9");

        var isElevenAlreadyImported = settings.ImportedRosterFingerprints.Contains("ROSTER_11");

        Assert.False(isElevenAlreadyImported);
    }

    [Fact]
    public void ImportedRosterFingerprints_DetectsSameRosterImportedTwice()
    {
        var settings = new AppSettings();
        settings.ImportedRosterFingerprints.Add("ROSTER_11");

        Assert.Contains("ROSTER_11", settings.ImportedRosterFingerprints);
    }

    [Fact]
    public void Clone_CopiesFingerprintListIndependently()
    {
        var settings = new AppSettings();
        settings.ImportedRosterFingerprints.Add("AAAA");

        var clone = settings.Clone();
        clone.ImportedRosterFingerprints.Add("BBBB");

        // 浅拷贝会让两个对象共享同一个 List，导致指纹互相污染。
        Assert.Single(settings.ImportedRosterFingerprints);
        Assert.Equal(2, clone.ImportedRosterFingerprints.Count);
    }

    [Fact]
    public void Load_MissingFingerprintField_ReturnsEmptyListWithoutThrowing()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("settings.json");
        File.WriteAllText(path, """{ "ballSize": 50 }""");

        var settings = new SettingsStore(path).Load();

        Assert.NotNull(settings.ImportedRosterFingerprints);
        Assert.Empty(settings.ImportedRosterFingerprints);
    }
}
