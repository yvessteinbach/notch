using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Notch;

/// <summary>Progress ring, starting at the top.</summary>
public sealed class Ring : Control
{
    double _value;
    IBrush _fill = Brushes.White;
    public double Value
    {
        get => _value;
        set
        {
            value = Math.Clamp(value, 0, 1);
            if (_value == value)
                return;
            _value = value;
            InvalidateVisual();
        }
    }
    public IBrush Fill
    {
        get => _fill;
        set
        {
            if (_fill == value)
                return;
            _fill = value;
            InvalidateVisual();
        }
    }
    public double Thickness { get; init; } = 4;
    public IBrush Track { get; set; } = Brushes.DimGray;

    public override void Render(DrawingContext dc)
    {
        var t = Thickness;
        double r = (Math.Min(Bounds.Width, Bounds.Height) - t) / 2,
            cx = Bounds.Width / 2,
            cy = Bounds.Height / 2;
        if (r <= 0)
            return;
        dc.DrawEllipse(null, new Pen(Track, t), new Point(cx, cy), r, r);
        var pen = new Pen(Fill, t, null, PenLineCap.Round);
        if (Value > 0.999)
        {
            dc.DrawEllipse(null, pen, new Point(cx, cy), r, r);
            return;
        }
        if (Value < 0.005)
            return;
        var a = Value * 2 * Math.PI;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new(cx, cy - r), false);
            c.ArcTo(new(cx + r * Math.Sin(a), cy - r * Math.Cos(a)), new(r, r), 0, a > Math.PI, SweepDirection.Clockwise);
            c.EndFigure(false);
        }
        dc.DrawGeometry(null, pen, g);
    }
}
