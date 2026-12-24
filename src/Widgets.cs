using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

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
    static readonly Dictionary<string, ImageSource?> Icons = [];

    /// <summary>Alles, was auch das Startmenü zeigt, inklusive Store-Apps.</summary>
    public static Task<List<AppEntry>> AllAsync()
    {
        var done = new TaskCompletionSource<List<AppEntry>>();
        // Die Shell verlangt einen STA-Thread.
        var t = new Thread(() =>
        {
            var list = new List<AppEntry>();
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
                foreach (var item in shell.NameSpace("shell:AppsFolder").Items())
                {
                    string id = item.Path, name = item.Name;
                    if (IsApp(id, name)) list.Add(new(id, name));
                }
            }
            catch (Exception e) { Log.Write("Apps auflisten", e); }
            done.SetResult(list.DistinctBy(a => a.Id).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList());
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        return done.Task;
    }

    internal static bool IsApp(string id, string name) =>
        !id.Contains("://") && !id.Contains('|') && !NotApps.Any(x => id.EndsWith(x, StringComparison.OrdinalIgnoreCase))
        && !name.Contains("uninstall", StringComparison.OrdinalIgnoreCase) && !name.Contains("deinstall", StringComparison.OrdinalIgnoreCase);

    public async Task<ImageSource?> IconAsync()
    {
        if (Icons.TryGetValue(Id, out var known)) return known;
        var icon = await Task.Run(() => Native.Thumbnail("shell:AppsFolder\\" + Id, 96));
        if (icon != null) Icons[Id] = icon;
        return icon;
    }

    public void Launch()
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { "shell:AppsFolder\\" + Id } }); }
        catch (System.ComponentModel.Win32Exception e) { Log.Write("App starten", e); }
    }
}

/// <summary>Auslastung seit der letzten Abfrage, 0 bis 1.</summary>
internal sealed class SystemLoad
{
    (ulong Idle, ulong Total) _last = Native.CpuTimes();
    public double Cpu { get; private set; }
    public double Memory { get; private set; }

    public void Sample()
    {
        var now = Native.CpuTimes();
        if (now.Total - _last.Total > 1_000_000) // mindestens 0,1 s Rechenzeit, sonst zu ungenau
        {
            Cpu = Math.Clamp(1 - (double)(now.Idle - _last.Idle) / (now.Total - _last.Total), 0, 1);
            _last = now;
        }
        Memory = Native.MemoryLoad();
    }
}

/// <summary>Fortschrittsring, beginnt oben.</summary>
public sealed class Ring : FrameworkElement
{
    double _value;
    Brush _fill = Brushes.White;
    public double Value { get => _value; set { _value = Math.Clamp(value, 0, 1); InvalidateVisual(); } }
    public Brush Fill { get => _fill; set { _fill = value; InvalidateVisual(); } }
    public double Thickness { get; init; } = 4;
    public Brush Track { get; set; } = Brushes.DimGray;

    protected override void OnRender(DrawingContext dc)
    {
        var t = Thickness;
        double r = (Math.Min(ActualWidth, ActualHeight) - t) / 2, cx = ActualWidth / 2, cy = ActualHeight / 2;
        if (r <= 0) return;
        dc.DrawEllipse(null, new Pen(Track, t), new(cx, cy), r, r);
        var pen = new Pen(Fill, t) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (Value > 0.999) { dc.DrawEllipse(null, pen, new(cx, cy), r, r); return; }
        if (Value < 0.005) return;
        var a = Value * 2 * Math.PI;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new(cx, cy - r), false, false);
            c.ArcTo(new(cx + r * Math.Sin(a), cy - r * Math.Cos(a)), new(r, r), 0, a > Math.PI, SweepDirection.Clockwise, true, true);
        }
        dc.DrawGeometry(null, pen, g);
    }
}
