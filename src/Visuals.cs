using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Notch;

/// <summary>Gedämpfte Feder: lässt sich mitten in der Bewegung umlenken, ohne zu springen.</summary>
internal sealed class Spring(double value)
{
    public double Value { get; private set; } = value;
    public double Target { get; set; } = value;
    double _v;

    public void Snap() { Value = Target; _v = 0; }

    public bool Step(double dt)
    {
        const double k = 380, c = 32;
        for (var i = 0; i < 4; i++)
        {
            var h = dt / 4;
            _v += (k * (Target - Value) - c * _v) * h;
            Value += _v * h;
        }
        if (Math.Abs(Target - Value) > 0.15 || Math.Abs(_v) > 2) return true;
        Snap();
        return false;
    }
}

/// <summary>Die schwarze Fläche der Notch. Sie wächst mit nach aussen geschwungenen Ecken aus dem oberen Rand.</summary>
public sealed class NotchFrame : Control
{
    static readonly IBrush Black = Brushes.Black;
    static readonly IPen Edge = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(0x26, 255, 255, 255)));
    Geometry? _shape;

    /// <summary>Gibt die Form zurück, damit sie auch den Inhalt beschneidet.</summary>
    internal Geometry Show(double center, double w, double h) { _shape = Build(center, w, h, 30); InvalidateVisual(); return _shape; }

    public override void Render(DrawingContext dc)
    {
        if (_shape == null) return;
        dc.DrawGeometry(Black, Edge, _shape);
    }

    static Geometry Build(double cx, double w, double h, double radius)
    {
        // Eingeklappt straffe Ecken wie bei der Notch am MacBook, beim Aufklappen werden sie weicher.
        // Unten 14 passt zum Cover: 8 Abstand + 6 Radius.
        double grow = Math.Max(0, h - NotchWindow.LiveHeight);
        double ear = Math.Min(Math.Min(10, 6 + grow * 0.1), h * 0.4), r = Math.Min(Math.Min(radius, 14 + grow * 0.25), h * 0.55), l = cx - w / 2, rt = cx + w / 2;
        var g = new StreamGeometry();
        using var c = g.Open();
        // Offen: Die Füllung schliesst sich von selbst, aber am Bildschirmrand entsteht keine helle Kontur.
        c.BeginFigure(new(l - ear, 0), true);
        c.QuadraticBezierTo(new(l, 0), new(l, ear));
        c.LineTo(new(l, h - r));
        c.CubicBezierTo(new(l, h - r * 0.4), new(l + r * 0.4, h), new(l + r, h));
        c.LineTo(new(rt - r, h));
        c.CubicBezierTo(new(rt - r * 0.4, h), new(rt, h - r * 0.4), new(rt, h - r));
        c.LineTo(new(rt, ear));
        c.QuadraticBezierTo(new(rt, 0), new(rt + ear, 0));
        c.EndFigure(false);
        return g;
    }
}

/// <summary>Akku wie in der Menüleiste von macOS. Ohne Akku im Gerät bleibt er unsichtbar.</summary>
public sealed class BatteryIcon : Control
{
    static readonly IBrush Green = Solid(0x32, 0xD1, 0x5B), Orange = Solid(0xFF, 0x9F, 0x0A), Red = Solid(0xFF, 0x45, 0x3A), Frame = Solid(0x7C, 0x7C, 0x82);
    static readonly IPen Outline = new Pen(Frame, 1).ToImmutable(), Gap = new Pen(Brushes.Black, 2.5, null, PenLineCap.Flat, PenLineJoin.Round).ToImmutable();
    static readonly Geometry Bolt = Geometry.Parse("M 13.6,0.4 L 7.6,7.3 L 11.4,7.3 L 10.4,12.6 L 16.4,5.7 L 12.6,5.7 Z");
    (double Level, bool Saver, bool Plugged) _state = (1, false, false);

    static IBrush Solid(byte r, byte g, byte b) => new ImmutableSolidColorBrush(Color.FromRgb(r, g, b));

    internal static IBrush ColorOf(double level, bool saver) => level < 0.1 ? Red : saver ? Orange : Green;

    public void Refresh()
    {
        var p = Platform.Current.Power;
        IsVisible = p.Battery;
        if (p.Battery) Show(Math.Round(p.Level, 2), p.Saver, p.Plugged);
    }

    internal void Show(double level, bool saver, bool plugged)
    {
        var tip = $"{T("Akku")} {Percent(level * 100)}" + (plugged ? "  ·  " + T("am Netz") : "") + (saver ? "  ·  " + T("Stromsparmodus") : "");
        if (_state == (level, saver, plugged) && tip.Equals(ToolTip.GetTip(this))) return;
        _state = (level, saver, plugged);
        ToolTip.SetTip(this, tip);
        InvalidateVisual();
    }

    /// <summary>Gezeichnet auf 27 x 13.</summary>
    public override void Render(DrawingContext dc)
    {
        var (level, saver, plugged) = _state;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 27, 13)); // Tooltip auch in den Lücken
        dc.DrawRectangle(null, Outline, new Rect(0.5, 0.5, 23, 12), 3.8, 3.8);
        using (dc.PushClip(new Rect(25, 0, 2, 13))) dc.DrawEllipse(Frame, null, new Point(25, 6.5), 1.6, 2.2);
        // Zuschneiden statt schmaler zeichnen: So bleibt die Rundung links auch bei wenig Ladung gleich.
        using (dc.PushClip(new Rect(2, 2, Math.Max(2, 20 * Math.Clamp(level, 0, 1)), 9))) dc.DrawRectangle(ColorOf(level, saver), null, new Rect(2, 2, 20, 9), 2.4, 2.4);
        if (!plugged) return;
        dc.DrawGeometry(Brushes.Black, Gap, Bolt);
        dc.DrawGeometry(Brushes.White, null, Bolt);
    }
}

/// <summary>Fünf Balken, die dem Audiopegel folgen.</summary>
public sealed class Waveform : Control
{
    static readonly double[] Weight = [0.55, 0.85, 1, 0.75, 0.5];
    readonly double[] _bars = new double[5];
    double _phase, _loudest;
    internal double Highest => _bars.Max();
    public IBrush Fill { get; set; } = Brushes.White;

    public void Push(double peak)
    {
        _phase += 0.55;
        // Windows misst nach dem Lautstärkeregler. Darum zählt der Pegel im Verhältnis zur lautesten Stelle der letzten Sekunden,
        // sonst bleiben bei leiser Musik nur Punkte. Unter 0.002 gilt als Stille.
        _loudest = Math.Max(Math.Max(peak, 0.002), _loudest * 0.995);
        var level = Math.Pow(Math.Clamp(peak / _loudest, 0, 1), 1.5);
        for (var i = 0; i < 5; i++)
        {
            var target = level * Weight[i] * (0.7 + 0.3 * Math.Sin(_phase + i * 1.9));
            _bars[i] += (target - _bars[i]) * (target > _bars[i] ? 0.6 : 0.25);
        }
        InvalidateVisual();
    }

    public override void Render(DrawingContext dc)
    {
        const double bw = 2.5;
        var gap = (Bounds.Width - 5 * bw) / 4;
        for (var i = 0; i < 5; i++)
        {
            var h = Math.Max(bw, Math.Min(1, _bars[i]) * Bounds.Height);
            dc.DrawRectangle(Fill, null, new Rect(i * (bw + gap), (Bounds.Height - h) / 2, bw, h), bw / 2, bw / 2);
        }
    }
}
