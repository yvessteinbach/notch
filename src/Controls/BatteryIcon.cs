using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Notch;

/// <summary>Battery like in the macOS menu bar. Invisible on devices without a battery.</summary>
public sealed class BatteryIcon : Control
{
    static readonly IBrush Green = Solid(0x32, 0xD1, 0x5B),
        Saver = new ImmutableSolidColorBrush(App.BrandColor),
        Red = Solid(0xFF, 0x45, 0x3A),
        Frame = Solid(0x7C, 0x7C, 0x82);
    static readonly IPen Outline = new Pen(Frame, 1).ToImmutable(),
        Gap = new Pen(Brushes.Black, 2.5, null, PenLineCap.Flat, PenLineJoin.Round).ToImmutable();
    static readonly Geometry Bolt = Geometry.Parse("M 13.6,0.4 L 7.6,7.3 L 11.4,7.3 L 10.4,12.6 L 16.4,5.7 L 12.6,5.7 Z");
    (double Level, bool Saver, bool Plugged) _state = (1, false, false);

    static IBrush Solid(byte r, byte g, byte b) => new ImmutableSolidColorBrush(Color.FromRgb(r, g, b));

    internal static IBrush ColorOf(double level, bool saver) =>
        level < 0.1 ? Red
        : saver ? Saver
        : Green;

    public void Refresh()
    {
        var p = Platform.Current.Power;
        IsVisible = p.Battery;
        if (p.Battery)
            Show(Math.Round(p.Level, 2), p.Saver, p.Plugged);
    }

    internal void Show(double level, bool saver, bool plugged)
    {
        var tip =
            $"{T("Battery")} {Percent(level * 100)}"
            + (plugged ? "  ·  " + T("plugged in") : "")
            + (saver ? "  ·  " + T("battery saver") : "");
        if (_state == (level, saver, plugged) && tip.Equals(Tip.GetContent(this)))
            return;
        _state = (level, saver, plugged);
        Tip.SetContent(this, tip);
        InvalidateVisual();
    }

    /// <summary>Drawn at 27 x 13.</summary>
    public override void Render(DrawingContext dc)
    {
        var (level, saver, plugged) = _state;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 27, 13)); // the pointer counts in the gaps too
        dc.DrawRectangle(null, Outline, new Rect(0.5, 0.5, 23, 12), 3.8, 3.8);
        using (dc.PushClip(new Rect(25, 0, 2, 13)))
            dc.DrawEllipse(Frame, null, new Point(25, 6.5), 1.6, 2.2);
        // Clip instead of drawing narrower, so the rounding on the left stays the same at low charge.
        using (dc.PushClip(new Rect(2, 2, Math.Max(2, 20 * Math.Clamp(level, 0, 1)), 9)))
            dc.DrawRectangle(ColorOf(level, saver), null, new Rect(2, 2, 20, 9), 2.4, 2.4);
        if (!plugged)
            return;
        dc.DrawGeometry(Brushes.Black, Gap, Bolt);
        dc.DrawGeometry(Brushes.White, null, Bolt);
    }
}
