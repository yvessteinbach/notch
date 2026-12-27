using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Notch;

/// <summary>The black surface of the notch. It grows out of the top edge with outward-curving corners.</summary>
public sealed class NotchFrame : Control
{
    static readonly IBrush Black = Brushes.Black;

    /// <summary>The shape starts above the display, so that neither a gap nor the outline shows at the top edge.</summary>
    const double Above = 4;
    Geometry? _shape;
    IPen? _edge;

    /// <summary>Returns the shape so it can clip the content as well.</summary>
    internal Geometry Show(double center, double w, double h)
    {
        _shape = Build(center, w, h, 30);
        // Collapsed, an outline would be a bright line along the screen edge. It fades in while the notch opens.
        var open = Math.Clamp((h - NotchWindow.LiveHeight) / 60, 0, 1);
        _edge = open == 0 ? null : new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb((byte)(0x26 * open), 255, 255, 255)));
        InvalidateVisual();
        return _shape;
    }

    public override void Render(DrawingContext dc)
    {
        if (_shape == null)
            return;
        dc.DrawGeometry(Black, _edge, _shape);
    }

    static Geometry Build(double cx, double w, double h, double radius)
    {
        // Collapsed it has tight corners like the notch of a MacBook, and they soften as it opens.
        // 14 at the bottom matches the cover: 8 margin + 6 radius.
        double grow = Math.Max(0, h - NotchWindow.LiveHeight);
        double ear = Math.Min(Math.Min(10, 6 + grow * 0.1), h * 0.4),
            r = Math.Min(Math.Min(radius, 14 + grow * 0.25), h * 0.55),
            l = cx - w / 2,
            rt = cx + w / 2;
        var g = new StreamGeometry();
        using var c = g.Open();
        // Left open: the fill closes by itself, but there is no bright outline along the screen edge.
        c.BeginFigure(new(l - ear, -Above), true);
        c.LineTo(new(l - ear, 0), false);
        c.QuadraticBezierTo(new(l, 0), new(l, ear));
        c.LineTo(new(l, h - r));
        c.CubicBezierTo(new(l, h - r * 0.4), new(l + r * 0.4, h), new(l + r, h));
        c.LineTo(new(rt - r, h));
        c.CubicBezierTo(new(rt - r * 0.4, h), new(rt, h - r * 0.4), new(rt, h - r));
        c.LineTo(new(rt, ear));
        c.QuadraticBezierTo(new(rt, 0), new(rt + ear, 0));
        c.LineTo(new(rt + ear, -Above), false);
        c.EndFigure(false);
        return g;
    }
}
