using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Notch;

/// <summary>Five bars that follow the audio level.</summary>
public sealed class Waveform : Control
{
    static readonly double[] Weight = [0.55, 0.85, 1, 0.75, 0.5];
    readonly double[] _bars = new double[5];
    double _phase,
        _loudest;
    internal double Highest => _bars.Max();
    public IBrush Fill { get; set; } = Brushes.White;

    public void Push(double peak)
    {
        _phase += 0.55;
        // Windows measures after the volume control, so the level is taken relative to the loudest moment of the last seconds.
        // Otherwise quiet music would only show dots. Below 0.002 counts as silence.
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
