using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Notch;

/// <summary>Ein Platz im Raster enthält "" (leer), die Kennung eines Widgets oder "app|KENNUNG|NAME".</summary>
internal static class Widgets
{
    public const int Slots = Board.Slots;
    public static readonly (string Id, string Name)[] BuiltIn =
        [("claude", "Claude"), ("chatgpt", "ChatGPT"), ("volume", "Lautstärke"), ("date", "Datum"), ("focus", "Fokus-Timer"), ("battery", "Akku"), ("system", "Auslastung")];

    public static List<string> Normalize(IEnumerable<string>? saved)
    {
        var seen = new HashSet<string>();
        var list = (saved ?? []).Take(Slots).Select(w => w != null && IsKnown(w) && seen.Add(w) ? w : "").ToList();
        while (list.Count < Slots) list.Add("");
        return list;
    }

    static bool IsKnown(string w) => BuiltIn.Any(b => b.Id == w) || AppOf(w) != null;
    public static string AppId(AppEntry a) => $"app|{a.Id}|{a.Name}";
    public static AppEntry? AppOf(string w) => w.Split('|', 3) is ["app", { Length: > 0 } id, var name] ? new(id, name) : null;
    public static string NameOf(string w) => AppOf(w)?.Name ?? T(BuiltIn.FirstOrDefault(b => b.Id == w).Name ?? "");
}

internal sealed record AppEntry(string Id, string Name)
{
    static readonly string[] NotApps = [".html", ".htm", ".txt", ".chm", ".pdf", ".url", ".rtf"];
    static readonly Dictionary<string, Bitmap> Icons = [];

    public static async Task<List<AppEntry>> AllAsync() =>
        (await Platform.Current.AppsAsync()).DistinctBy(a => a.Id).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    internal static bool IsApp(string id, string name) =>
        !id.Contains("://") && !id.Contains('|') && !NotApps.Any(x => id.EndsWith(x, StringComparison.OrdinalIgnoreCase))
        && !name.Contains("uninstall", StringComparison.OrdinalIgnoreCase) && !name.Contains("deinstall", StringComparison.OrdinalIgnoreCase);

    public async Task<Bitmap?> IconAsync()
    {
        if (Icons.TryGetValue(Id, out var known)) return known;
        var icon = await Task.Run(() => Platform.Current.AppIcon(Id, 96));
        if (icon != null) Icons[Id] = icon;
        return icon;
    }

    public void Launch() => Platform.Current.Launch(this);
}

/// <summary>Auslastung seit der letzten Abfrage, 0 bis 1.</summary>
internal sealed class SystemLoad
{
    (ulong Idle, ulong Total) _last = Platform.Current.CpuTimes;
    public double Cpu { get; private set; }
    public double Memory { get; private set; }

    public void Sample()
    {
        var now = Platform.Current.CpuTimes;
        if (now.Total > _last.Total && now.Total - _last.Total > Platform.Current.CpuTick)
        {
            Cpu = Math.Clamp(1 - (double)(now.Idle - _last.Idle) / (now.Total - _last.Total), 0, 1);
            _last = now;
        }
        Memory = Platform.Current.MemoryLoad;
    }
}

/// <summary>Fortschrittsring, beginnt oben.</summary>
public sealed class Ring : Control
{
    double _value;
    IBrush _fill = Brushes.White;
    public double Value { get => _value; set { value = Math.Clamp(value, 0, 1); if (_value == value) return; _value = value; InvalidateVisual(); } }
    public IBrush Fill { get => _fill; set { if (_fill == value) return; _fill = value; InvalidateVisual(); } }
    public double Thickness { get; init; } = 4;
    public IBrush Track { get; set; } = Brushes.DimGray;

    public override void Render(DrawingContext dc)
    {
        var t = Thickness;
        double r = (Math.Min(Bounds.Width, Bounds.Height) - t) / 2, cx = Bounds.Width / 2, cy = Bounds.Height / 2;
        if (r <= 0) return;
        dc.DrawEllipse(null, new Pen(Track, t), new Point(cx, cy), r, r);
        var pen = new Pen(Fill, t, null, PenLineCap.Round);
        if (Value > 0.999) { dc.DrawEllipse(null, pen, new Point(cx, cy), r, r); return; }
        if (Value < 0.005) return;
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
