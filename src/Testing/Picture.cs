using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Notch;

/// <summary>Renders the window in front of a neutral backdrop, at twice the size.</summary>
internal static class Picture
{
    const int Scale = 2;

    public static void Save(NotchWindow window, Size area, string path)
    {
        using var stage = new RenderTargetBitmap(new((int)window.Width * Scale, (int)window.Height * Scale), new(96 * Scale, 96 * Scale));
        stage.Render(window.Stage);
        using var all = new RenderTargetBitmap(new((int)area.Width * Scale, (int)area.Height * Scale), new(96 * Scale, 96 * Scale));
        using (var dc = all.CreateDrawingContext())
        {
            dc.DrawRectangle(Gradient(0xFF6C86A8, 0xFFC1D6E6, new(0.87, 0.5)), null, new Rect(area));
            dc.DrawImage(stage, new Rect(area * Scale), new Rect(area));
        }
        all.Save(path, new PngBitmapEncoderOptions());
    }

    /// <summary>A made-up album cover.</summary>
    public static Bitmap Cover()
    {
        using var b = new RenderTargetBitmap(new(300, 300));
        using (var dc = b.CreateDrawingContext())
        {
            dc.DrawRectangle(Gradient(0xFF1B2A6B, 0xFF558CB3, new(0.5, 0.87)), null, new Rect(0, 0, 300, 300));
            dc.DrawEllipse(new SolidColorBrush(0xFFA6CDEA), null, new Point(190, 120), 60, 60);
        }
        // Through a file, like a real cover.
        var png = new MemoryStream();
        b.Save(png, new PngBitmapEncoderOptions());
        png.Position = 0;
        return new(png);
    }

    static LinearGradientBrush Gradient(uint from, uint to, Point end) =>
        new()
        {
            StartPoint = RelativePoint.TopLeft,
            EndPoint = new(end, RelativeUnit.Relative),
            GradientStops = { new(Color.FromUInt32(from), 0), new(Color.FromUInt32(to), 1) },
        };
}
