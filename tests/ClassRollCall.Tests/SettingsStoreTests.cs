using System.Text.Json;
using ClassRollCall.Core;
using Xunit;

namespace ClassRollCall.Tests;

public class SettingsStoreTests
{
    /// <summary>
    /// The corrupt-JSON cases below deliberately exercise AppLog.Error. Redirect the log first so
    /// those entries never land in the real %LOCALAPPDATA%\ClassRollCall\logs\app.log.
    /// </summary>
    public SettingsStoreTests() => TestLogIsolation.EnsureRedirected();

    [Fact]
    public void Load_MissingFile_ReturnsDefaultsWithoutThrowing()
    {
        using var temp = new TempDirectory();
        var store = new SettingsStore(temp.Combine("does-not-exist.json"));

        var settings = store.Load();

        Assert.Equal(AppSettings.DefaultBallSize, settings.BallSize);
        Assert.Equal(AppSettings.DefaultBallOpacity, settings.BallOpacity);
        Assert.Equal(AppSettings.DefaultBallCornerRadius, settings.BallCornerRadius);
        Assert.Equal(AppSettings.DefaultPanelWidth, settings.PanelWidth);
        Assert.Equal(AppSettings.DefaultPanelHeight, settings.PanelHeight);
        Assert.False(File.Exists(store.FilePath));
    }

    [Fact]
    public void SaveThenLoad_RoundTripsAllValues()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("settings.json");
        var store = new SettingsStore(path);

        var saved = new AppSettings
        {
            BallSize = 96,
            BallOpacity = 55,
            BallCornerRadius = 25,
            BallLeft = 111.5,
            BallTop = 222.25,
            PanelWidth = 480,
            PanelHeight = 360,
            PanelLeft = 333,
            PanelTop = 444,
            NameFontSize = 72,
            PanelOpacity = 85,
            AutoStart = false,
            ShowTrayIcon = false,
            AnimationEnabled = false,
            TopmostKeepAlive = false,
            CurrentClassId = 12,
            FirstRunCompleted = true,
        };

        store.Save(saved);
        Assert.True(File.Exists(path), "Save should have written the settings file.");

        var loaded = store.Load();

        Assert.Equal(saved.BallSize, loaded.BallSize);
        Assert.Equal(saved.BallOpacity, loaded.BallOpacity);
        Assert.Equal(saved.BallCornerRadius, loaded.BallCornerRadius);
        Assert.Equal(saved.BallLeft, loaded.BallLeft);
        Assert.Equal(saved.BallTop, loaded.BallTop);
        Assert.Equal(saved.PanelWidth, loaded.PanelWidth);
        Assert.Equal(saved.PanelHeight, loaded.PanelHeight);
        Assert.Equal(saved.PanelLeft, loaded.PanelLeft);
        Assert.Equal(saved.PanelTop, loaded.PanelTop);
        Assert.Equal(saved.NameFontSize, loaded.NameFontSize);
        Assert.Equal(saved.PanelOpacity, loaded.PanelOpacity);
        Assert.Equal(saved.AutoStart, loaded.AutoStart);
        Assert.Equal(saved.ShowTrayIcon, loaded.ShowTrayIcon);
        Assert.Equal(saved.AnimationEnabled, loaded.AnimationEnabled);
        Assert.Equal(saved.TopmostKeepAlive, loaded.TopmostKeepAlive);
        Assert.Equal(saved.CurrentClassId, loaded.CurrentClassId);
        Assert.Equal(saved.FirstRunCompleted, loaded.FirstRunCompleted);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsNaNPositionsAsNaN()
    {
        using var temp = new TempDirectory();
        var store = new SettingsStore(temp.Combine("settings.json"));

        var saved = new AppSettings
        {
            BallLeft = double.NaN,
            BallTop = double.NaN,
            PanelLeft = double.NaN,
            PanelTop = double.NaN,
        };

        store.Save(saved);
        var loaded = store.Load();

        Assert.True(double.IsNaN(loaded.BallLeft));
        Assert.True(double.IsNaN(loaded.BallTop));
        Assert.True(double.IsNaN(loaded.PanelLeft));
        Assert.True(double.IsNaN(loaded.PanelTop));
    }

    [Fact]
    public void Save_ClampsOutOfRangeValuesOnDisk()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("settings.json");
        var store = new SettingsStore(path);

        store.Save(new AppSettings
        {
            BallSize = 9999,
            BallOpacity = -5,
            PanelWidth = 5,
            NameFontSize = 5000,
        });

        var loaded = store.Load();

        Assert.Equal(AppSettings.MaxBallSize, loaded.BallSize);
        Assert.Equal(AppSettings.MinBallOpacity, loaded.BallOpacity);
        Assert.Equal(AppSettings.MinPanelWidth, loaded.PanelWidth);
        Assert.Equal(240, loaded.NameFontSize);
    }

    [Fact]
    public void Save_CreatesMissingDirectory()
    {
        using var temp = new TempDirectory();
        var nested = Path.Combine(temp.Path, "nested", "deeper", "settings.json");
        var store = new SettingsStore(nested);

        store.Save(new AppSettings());

        Assert.True(File.Exists(nested));
    }

    [Fact]
    public void Save_WritesCamelCaseJson()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("settings.json");
        new SettingsStore(path).Save(new AppSettings { BallSize = 77 });

        var json = File.ReadAllText(path);
        using var document = JsonDocument.Parse(json);

        Assert.True(document.RootElement.TryGetProperty("ballSize", out var ballSize));
        Assert.Equal(77, ballSize.GetDouble());
        Assert.False(document.RootElement.TryGetProperty("BallSize", out _));
    }

    [Fact]
    public void Load_CorruptJson_FallsBackToDefaultsWithoutThrowing()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("settings.json");
        File.WriteAllText(path, "{ this is not valid json ][");
        var store = new SettingsStore(path);

        var settings = store.Load();

        Assert.Equal(AppSettings.DefaultBallSize, settings.BallSize);
        Assert.Equal(AppSettings.DefaultBallOpacity, settings.BallOpacity);
        Assert.Equal(AppSettings.DefaultBallCornerRadius, settings.BallCornerRadius);
        Assert.Equal(AppSettings.DefaultPanelWidth, settings.PanelWidth);
        Assert.Equal(AppSettings.DefaultPanelHeight, settings.PanelHeight);
        Assert.Equal(0, settings.NameFontSize);
    }

    [Fact]
    public void Load_EmptyFile_FallsBackToDefaultsWithoutThrowing()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("settings.json");
        File.WriteAllText(path, string.Empty);
        var store = new SettingsStore(path);

        var settings = store.Load();

        Assert.Equal(AppSettings.DefaultBallSize, settings.BallSize);
    }

    [Fact]
    public void Load_TruncatedJson_FallsBackToDefaultsWithoutThrowing()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("settings.json");
        File.WriteAllText(path, "{ \"ballSize\": 90, ");
        var store = new SettingsStore(path);

        var settings = store.Load();

        Assert.Equal(AppSettings.DefaultBallSize, settings.BallSize);
    }

    [Fact]
    public void Load_PartialJson_KeepsProvidedValuesAndDefaultsTheRest()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("settings.json");
        File.WriteAllText(path, "{ \"ballSize\": 90, \"ballOpacity\": 40 }");
        var store = new SettingsStore(path);

        var settings = store.Load();

        Assert.Equal(90, settings.BallSize);
        Assert.Equal(40, settings.BallOpacity);
        Assert.Equal(AppSettings.DefaultBallCornerRadius, settings.BallCornerRadius);
        Assert.Equal(AppSettings.DefaultPanelWidth, settings.PanelWidth);
    }

    [Fact]
    public void Load_ClampsOutOfRangeValuesFromDisk()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("settings.json");
        File.WriteAllText(path, "{ \"ballSize\": 100000, \"panelOpacity\": 3, \"ballCornerRadius\": -40 }");
        var store = new SettingsStore(path);

        var settings = store.Load();

        Assert.Equal(AppSettings.MaxBallSize, settings.BallSize);
        Assert.Equal(40, settings.PanelOpacity);
        Assert.Equal(0, settings.BallCornerRadius);
    }

    [Fact]
    public void Load_AfterSave_OverwritesPreviousContent()
    {
        using var temp = new TempDirectory();
        var store = new SettingsStore(temp.Combine("settings.json"));

        store.Save(new AppSettings { BallSize = 50, CurrentClassId = 3 });
        store.Save(new AppSettings { BallSize = 120, CurrentClassId = 8 });

        var loaded = store.Load();
        Assert.Equal(120, loaded.BallSize);
        Assert.Equal(8, loaded.CurrentClassId);
        Assert.False(File.Exists(store.FilePath + ".tmp"), "The temporary file should not be left behind.");
    }

    [Fact]
    public void Constructor_ExplicitPath_IsUsedAsIs()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("custom-settings.json");

        var store = new SettingsStore(path);

        Assert.Equal(path, store.FilePath);
    }
}
