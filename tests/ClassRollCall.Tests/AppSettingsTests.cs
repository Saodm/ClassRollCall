using ClassRollCall.Core;

namespace ClassRollCall.Tests;

public class AppSettingsTests
{
    [Fact]
    public void Defaults_MatchDocumentedValues()
    {
        var settings = new AppSettings();

        Assert.Equal(50, settings.BallSize);
        Assert.Equal(50, settings.BallOpacity);
        Assert.Equal(70, settings.BallCornerRadius);
        Assert.Equal(300, settings.PanelWidth);
        Assert.Equal(300, settings.PanelHeight);
        Assert.Equal(0, settings.NameFontSize);
        Assert.Equal(100, settings.PanelOpacity);
        Assert.True(double.IsNaN(settings.BallLeft));
        Assert.True(double.IsNaN(settings.BallTop));
        Assert.True(double.IsNaN(settings.PanelLeft));
        Assert.True(double.IsNaN(settings.PanelTop));
    }

    [Theory]
    [InlineData(10, 40)]
    [InlineData(-500, 40)]
    [InlineData(500, 140)]
    [InlineData(40, 40)]
    [InlineData(140, 140)]
    [InlineData(90, 90)]
    public void Clamp_BallSize(double input, double expected)
    {
        var settings = new AppSettings { BallSize = input };

        settings.Clamp();

        Assert.Equal(expected, settings.BallSize);
    }

    [Theory]
    [InlineData(5, 20)]
    [InlineData(-1, 20)]
    [InlineData(150, 100)]
    [InlineData(20, 20)]
    [InlineData(100, 100)]
    [InlineData(70, 70)]
    public void Clamp_BallOpacity(double input, double expected)
    {
        var settings = new AppSettings { BallOpacity = input };

        settings.Clamp();

        Assert.Equal(expected, settings.BallOpacity);
    }

    [Theory]
    [InlineData(-20, 0)]
    [InlineData(300, 100)]
    [InlineData(0, 0)]
    [InlineData(100, 100)]
    [InlineData(55, 55)]
    public void Clamp_BallCornerRadius(double input, double expected)
    {
        var settings = new AppSettings { BallCornerRadius = input };

        settings.Clamp();

        Assert.Equal(expected, settings.BallCornerRadius);
    }

    [Theory]
    [InlineData(100, 260)]
    [InlineData(5000, 640)]
    [InlineData(260, 260)]
    [InlineData(640, 640)]
    [InlineData(400, 400)]
    public void Clamp_PanelWidth(double input, double expected)
    {
        var settings = new AppSettings { PanelWidth = input };

        settings.Clamp();

        Assert.Equal(expected, settings.PanelWidth);
    }

    [Theory]
    [InlineData(50, 200)]
    [InlineData(5000, 620)]
    [InlineData(200, 200)]
    [InlineData(620, 620)]
    [InlineData(300, 300)]
    public void Clamp_PanelHeight(double input, double expected)
    {
        var settings = new AppSettings { PanelHeight = input };

        settings.Clamp();

        Assert.Equal(expected, settings.PanelHeight);
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(500, 240)]
    [InlineData(0, 0)]
    [InlineData(240, 240)]
    [InlineData(48, 48)]
    public void Clamp_NameFontSize(double input, double expected)
    {
        var settings = new AppSettings { NameFontSize = input };

        settings.Clamp();

        Assert.Equal(expected, settings.NameFontSize);
    }

    [Theory]
    [InlineData(10, 40)]
    [InlineData(500, 100)]
    [InlineData(40, 40)]
    [InlineData(100, 100)]
    public void Clamp_PanelOpacity(double input, double expected)
    {
        var settings = new AppSettings { PanelOpacity = input };

        settings.Clamp();

        Assert.Equal(expected, settings.PanelOpacity);
    }

    [Fact]
    public void Clamp_NaNGeometry_FallsBackToDefaults()
    {
        var settings = new AppSettings
        {
            BallSize = double.NaN,
            BallOpacity = double.NaN,
            BallCornerRadius = double.NaN,
            PanelWidth = double.NaN,
            PanelHeight = double.NaN,
            NameFontSize = double.NaN,
            PanelOpacity = double.NaN,
        };

        settings.Clamp();

        Assert.Equal(AppSettings.DefaultBallSize, settings.BallSize);
        Assert.Equal(AppSettings.DefaultBallOpacity, settings.BallOpacity);
        Assert.Equal(AppSettings.DefaultBallCornerRadius, settings.BallCornerRadius);
        Assert.Equal(AppSettings.DefaultPanelWidth, settings.PanelWidth);
        Assert.Equal(AppSettings.DefaultPanelHeight, settings.PanelHeight);
        Assert.Equal(AppSettings.DefaultNameFontSize, settings.NameFontSize);
        Assert.Equal(100, settings.PanelOpacity);
    }

    [Fact]
    public void Clamp_NaNAndInfinitePositions_StayNaN()
    {
        var settings = new AppSettings
        {
            BallLeft = double.NaN,
            BallTop = double.PositiveInfinity,
            PanelLeft = double.NegativeInfinity,
            PanelTop = double.NaN,
        };

        settings.Clamp();

        Assert.True(double.IsNaN(settings.BallLeft), "BallLeft should stay NaN (use default position).");
        Assert.True(double.IsNaN(settings.BallTop), "BallTop infinity should become NaN.");
        Assert.True(double.IsNaN(settings.PanelLeft), "PanelLeft infinity should become NaN.");
        Assert.True(double.IsNaN(settings.PanelTop), "PanelTop should stay NaN (follow the ball).");
    }

    [Fact]
    public void Clamp_KeepsValidPositions()
    {
        var settings = new AppSettings
        {
            BallLeft = 100,
            BallTop = 200,
            PanelLeft = 300,
            PanelTop = 400,
        };

        settings.Clamp();

        Assert.Equal(100, settings.BallLeft);
        Assert.Equal(200, settings.BallTop);
        Assert.Equal(300, settings.PanelLeft);
        Assert.Equal(400, settings.PanelTop);
    }

    [Fact]
    public void ResetBallAppearance_RestoresDocumentedDefaults()
    {
        var settings = new AppSettings
        {
            BallSize = 120,
            BallOpacity = 30,
            BallCornerRadius = 10,
            BallLeft = 11,
            BallTop = 22,
        };

        settings.ResetBallAppearance();

        Assert.Equal(50, settings.BallSize);
        Assert.Equal(50, settings.BallOpacity);
        Assert.Equal(70, settings.BallCornerRadius);
        // Only appearance is reset; position is untouched.
        Assert.Equal(11, settings.BallLeft);
        Assert.Equal(22, settings.BallTop);
    }

    [Fact]
    public void ResetPanelSize_RestoresDocumentedDefaults()
    {
        var settings = new AppSettings
        {
            PanelWidth = 600,
            PanelHeight = 600,
            NameFontSize = 96,
            PanelOpacity = 45,
            PanelLeft = 33,
            PanelTop = 44,
        };

        settings.ResetPanelSize();

        Assert.Equal(300, settings.PanelWidth);
        Assert.Equal(300, settings.PanelHeight);
        Assert.Equal(0, settings.NameFontSize);
        Assert.Equal(100, settings.PanelOpacity);
        // Only size is reset; position is untouched.
        Assert.Equal(33, settings.PanelLeft);
        Assert.Equal(44, settings.PanelTop);
    }

    [Fact]
    public void ClearPanelPosition_SetsNaNAndKeepsBallPosition()
    {
        var settings = new AppSettings
        {
            BallLeft = 10,
            BallTop = 20,
            PanelLeft = 30,
            PanelTop = 40,
        };

        settings.ClearPanelPosition();

        Assert.True(double.IsNaN(settings.PanelLeft));
        Assert.True(double.IsNaN(settings.PanelTop));
        Assert.Equal(10, settings.BallLeft);
        Assert.Equal(20, settings.BallTop);
    }

    [Fact]
    public void Clone_CopiesValuesWithoutSharingState()
    {
        var settings = new AppSettings { BallSize = 99, CurrentClassId = 7 };

        var clone = settings.Clone();
        clone.BallSize = 42;
        clone.CurrentClassId = 9;

        Assert.Equal(99, settings.BallSize);
        Assert.Equal(7, settings.CurrentClassId);
        Assert.Equal(42, clone.BallSize);
        Assert.Equal(9, clone.CurrentClassId);
    }
}
