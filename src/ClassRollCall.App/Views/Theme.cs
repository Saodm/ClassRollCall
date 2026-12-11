using System.Windows;
using System.Windows.Media;

namespace ClassRollCall.App.Views;

public static class Theme
{
    public static readonly Brush PanelBackground = Freeze(new LinearGradientBrush(
        Color.FromRgb(0x1B, 0x22, 0x33), Color.FromRgb(0x11, 0x17, 0x24), 90));

    public static readonly Brush CardBackground = Freeze(new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF)));

    public static readonly Brush Primary = Freeze(new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6)));

    public static readonly Brush PrimaryHover = Freeze(new SolidColorBrush(Color.FromRgb(0x2E, 0x6F, 0xE0)));

    public static readonly Brush PrimaryPressed = Freeze(new SolidColorBrush(Color.FromRgb(0x25, 0x5C, 0xC0)));

    public static readonly Brush Secondary = Freeze(new SolidColorBrush(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF)));

    public static readonly Brush SecondaryHover = Freeze(new SolidColorBrush(Color.FromArgb(0x48, 0xFF, 0xFF, 0xFF)));

    public static readonly Brush TextPrimary = Freeze(new SolidColorBrush(Color.FromRgb(0xF5, 0xF8, 0xFF)));

    public static readonly Brush TextSecondary = Freeze(new SolidColorBrush(Color.FromRgb(0xA9, 0xB6, 0xCE)));

    public static readonly Brush TextMuted = Freeze(new SolidColorBrush(Color.FromRgb(0x7B, 0x89, 0xA3)));

    public static readonly Brush NameBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF)));

    public static readonly Brush AccentWarn = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x4A)));

    public static readonly Brush AccentError = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B)));

    public static readonly Brush Border = Freeze(new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)));

    public static readonly FontFamily UiFont = new("Microsoft YaHei UI, Microsoft YaHei, Segoe UI");

    public static readonly FontFamily NumberFont = new("Segoe UI, Microsoft YaHei UI");

    private static Brush Freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
