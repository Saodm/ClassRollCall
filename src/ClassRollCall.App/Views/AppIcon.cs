using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ClassRollCall.App.Views;

/// <summary>从程序内嵌资源加载应用图标（EXE 图标、窗口图标、托盘图标共用同一份 .ico）。</summary>
internal static class AppIcon
{
    private const string ResourcePath = "pack://application:,,,/assets/app.ico";

    private static ImageSource? _wpfIcon;
    private static System.Drawing.Icon? _drawingIcon;

    /// <summary>WPF 窗口图标。</summary>
    public static ImageSource? Load()
    {
        if (_wpfIcon is not null)
        {
            return _wpfIcon;
        }

        try
        {
            var info = Application.GetResourceStream(new Uri(ResourcePath, UriKind.Absolute));
            if (info is null)
            {
                return null;
            }

            using var stream = info.Stream;
            var decoder = new IconBitmapDecoder(
                stream,
                BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.OnLoad);
            var frame = decoder.Frames.OrderByDescending(f => f.PixelWidth).FirstOrDefault();
            frame?.Freeze();
            _wpfIcon = frame;
            return _wpfIcon;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>System.Drawing 图标（托盘使用）。</summary>
    public static System.Drawing.Icon? LoadDrawingIcon()
    {
        if (_drawingIcon is not null)
        {
            return _drawingIcon;
        }

        try
        {
            var info = Application.GetResourceStream(new Uri(ResourcePath, UriKind.Absolute));
            if (info is null)
            {
                return null;
            }

            using var stream = info.Stream;
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            copy.Position = 0;
            _drawingIcon = new System.Drawing.Icon(copy, 32, 32);
            return _drawingIcon;
        }
        catch
        {
            return null;
        }
    }
}
