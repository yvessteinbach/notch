using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO.Compression;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Notch;

internal static class Log
{
    public static void Write(string what, Exception e)
    {
        try { Directory.CreateDirectory(Settings.Folder); File.AppendAllText(Path.Combine(Settings.Folder, "notch.log"), $"{DateTime.Now:s} {what}: {e.GetType().Name} {e.Message}\n"); }
        catch (IOException) { }
    }
}

public sealed class Settings
{
    // Bewusst nicht in AppData: gut auffindbar und leicht zu löschen.
    public static string Folder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".notch");
    static string File_ => Path.Combine(Folder, "settings.json");

    /// <summary>"de", "en" oder leer für die Sprache von Windows.</summary>
    public string? Language { get; set; }
    public bool RecordClipboard { get; set; } = true;
    public bool ShowLive { get; set; } = true;
    /// <summary>Lautstärke, Helligkeit, Akku und Feststelltaste kurz in der Notch zeigen.</summary>
    public bool ShowHuds { get; set; } = true;
    /// <summary>Melden, wenn eine Session von Claude oder Codex fertig ist oder wartet.</summary>
    public bool ShowAgents { get; set; } = true;
    public int FocusMinutes { get; set; } = 25;
    public List<string> Files { get; set; } = [];
    /// <summary>Die sechs Plätze im Raster, siehe <see cref="Notch.Widgets"/>.</summary>
    public List<string> Widgets { get; set; } = ["claude", "date", "focus", "battery", "system", ""];
    /// <summary>Grösse in Kacheln, zum Beispiel "2x1". Wer fehlt, belegt eine.</summary>
    public Dictionary<string, string> WidgetSizes { get; set; } = [];
    /// <summary>Ordner, in dem Claude arbeitet. Leer: Benutzerordner.</summary>
    public string? ClaudeFolder { get; set; }
    public string? ChatGptFolder { get; set; }

    public static Settings Load()
    {
        try { return File.Exists(File_) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(File_)) ?? new() : new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { Log.Write("Einstellungen laden", e); return new(); }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var tmp = File_ + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, File_, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("Einstellungen speichern", e); }
    }
}

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Raise(string name) => PropertyChanged?.Invoke(this, new(name));
}

// ---------- Datei-Ablage ----------

public sealed class ShelfItem(string path) : Observable
{
    bool _selected;
    ImageSource? _icon;
    public string FullPath { get; } = path;
    public string Name { get; } = Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } n ? n : path;
    public bool Selected { get => _selected; set { _selected = value; Raise(nameof(Selected)); } }
    public ImageSource? Icon { get => _icon; set { _icon = value; Raise(nameof(Icon)); } }
    public bool Exists => File.Exists(FullPath) || Directory.Exists(FullPath);
}

/// <summary>Merkt sich Verweise auf Dateien. Die Originale werden nie verschoben oder gelöscht.</summary>
public sealed class Shelf
{
    readonly Settings _settings;
    public ObservableCollection<ShelfItem> Items { get; } = [];

    public Shelf(Settings settings)
    {
        _settings = settings;
        foreach (var f in settings.Files.ToList()) Insert(f);
        Items.CollectionChanged += (_, _) => { _settings.Files = Items.Select(i => i.FullPath).ToList(); _settings.Save(); };
    }

    void Insert(string path)
    {
        if (Items.Any(i => i.FullPath.Equals(path, StringComparison.OrdinalIgnoreCase))) return;
        var item = new ShelfItem(path);
        if (!item.Exists) return;
        Items.Add(item);
        _ = LoadIcon(item);
    }

    static async Task LoadIcon(ShelfItem item)
    {
        // Bei frisch erstellten Dateien ist die Shell manchmal noch nicht bereit.
        for (var i = 0; i < 4 && item.Icon == null; i++)
        {
            if (i > 0) await Task.Delay(400 * i);
            item.Icon = await Task.Run(() => Native.Thumbnail(item.FullPath, 96));
        }
    }

    public void Add(IEnumerable<string> paths) { foreach (var p in paths) Insert(p); }

    public void RemoveMissing() { foreach (var i in Items.Where(i => !i.Exists).ToList()) Items.Remove(i); }

    /// <summary>Auswahl, oder alles, wenn nichts ausgewählt ist.</summary>
    public List<ShelfItem> Targets()
    {
        var sel = Items.Where(i => i.Selected).ToList();
        return sel.Count > 0 ? sel : Items.ToList();
    }

    public static string Unique(string path)
    {
        if (!File.Exists(path)) return path;
        var stem = Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path));
        for (var n = 2; ; n++) if (!File.Exists($"{stem} ({n}).zip")) return $"{stem} ({n}).zip";
    }

    /// <summary>Packt die Dateien in ein ZIP neben der ersten Datei.</summary>
    public static async Task<string> ZipAsync(IReadOnlyList<string> paths)
    {
        var dir = Path.GetDirectoryName(paths[0].TrimEnd('\\')) ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var target = Unique(Path.Combine(dir, paths.Count == 1 ? Path.GetFileNameWithoutExtension(paths[0]) + ".zip" : T("Archiv") + ".zip"));
        await Task.Run(() =>
        {
            try
            {
                using var zip = ZipFile.Open(target, ZipArchiveMode.Create);
                var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in paths)
                {
                    // Gleichnamige Dateien aus verschiedenen Ordnern nicht überschreiben.
                    var name = Path.GetFileName(p.TrimEnd('\\'));
                    var root = name;
                    for (var n = 2; !used.Add(root); n++) root = $"{Path.GetFileNameWithoutExtension(name)} ({n}){Path.GetExtension(name)}";
                    if (!Directory.Exists(p)) { zip.CreateEntryFromFile(p, root); continue; }
                    zip.CreateEntry(root + "/");
                    foreach (var f in Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories))
                        zip.CreateEntryFromFile(f, root + "/" + Path.GetRelativePath(p, f).Replace('\\', '/'));
                }
            }
            catch { File.Delete(target); throw; }
        });
        return target;
    }
}

// ---------- Zwischenablage ----------

public sealed class ClipItem
{
    public string? Text { get; init; }
    public BitmapSource? Image { get; init; }
    public string[]? Files { get; init; }
    public DateTime At { get; init; } = DateTime.Now;

    public bool IsImage => Image != null;
    public string Time => At.ToString("HH:mm");
    public string Glyph => Files != null ? "\uE8B7" : IsLink ? "\uE71B" : "\uE8A5";
    bool IsLink => Text != null && Uri.TryCreate(Text.Trim(), UriKind.Absolute, out var u) && u.Scheme is "http" or "https";
    public string Preview => Files != null ? string.Join(", ", Files.Select(Path.GetFileName))
        : Image != null ? T("Bild · {0} × {1}", Image.PixelWidth, Image.PixelHeight)
        : string.Join(' ', Text![..Math.Min(Text!.Length, 400)].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public bool SameAs(ClipItem o) =>
        Text != null ? Text == o.Text
        : Files != null ? o.Files != null && Files.SequenceEqual(o.Files)
        : Image != null && o.Image != null && Image.PixelWidth == o.Image.PixelWidth && Image.PixelHeight == o.Image.PixelHeight && Pixels(Image).SequenceEqual(Pixels(o.Image));

    static byte[] Pixels(BitmapSource s)
    {
        var stride = (s.PixelWidth * s.Format.BitsPerPixel + 7) / 8;
        var d = new byte[stride * s.PixelHeight];
        s.CopyPixels(d, stride, 0);
        return d;
    }

    public System.Windows.DataObject ToData()
    {
        var d = new System.Windows.DataObject();
        if (Text != null) d.SetText(Text);
        if (Image != null) d.SetImage(Image);
        if (Files != null) { var c = new StringCollection(); c.AddRange(Files); d.SetFileDropList(c); }
        return d;
    }
}

/// <summary>Verlauf nur im Arbeitsspeicher, nichts davon landet auf der Festplatte.</summary>
public sealed class ClipboardHistory(Settings settings)
{
    const int MaxItems = 50, MaxImages = 10;
    // Damit markieren Passwortmanager Inhalte, die niemand aufzeichnen soll.
    static readonly string[] Private = ["ExcludeClipboardContentFromMonitorProcessing", "Clipboard Viewer Ignore"];
    public ObservableCollection<ClipItem> Items { get; } = [];

    public async Task CaptureAsync()
    {
        if (!settings.RecordClipboard) return;
        for (var attempt = 0; attempt < 4; attempt++)
        {
            await Task.Delay(60 + attempt * 80);
            try
            {
                var data = System.Windows.Clipboard.GetDataObject();
                if (data != null && !IsPrivate(data) && Read(data) is { } item) Add(item);
                return;
            }
            // Eine andere App hält die Zwischenablage gerade offen: nochmals versuchen.
            catch (System.Runtime.InteropServices.ExternalException) { }
            catch (Exception e) { Log.Write("Zwischenablage lesen", e); return; }
        }
    }

    internal static bool IsPrivate(System.Windows.IDataObject d)
    {
        if (Private.Any(f => d.GetDataPresent(f, false))) return true;
        const string history = "CanIncludeInClipboardHistory";
        return d.GetDataPresent(history, false) && d.GetData(history, false) is MemoryStream m && m.Length >= 4 && m.ReadByte() == 0;
    }

    static ClipItem? Read(System.Windows.IDataObject d)
    {
        if (d.GetDataPresent(System.Windows.DataFormats.FileDrop) && d.GetData(System.Windows.DataFormats.FileDrop) is string[] { Length: > 0 } files) return new() { Files = files };
        if (d.GetDataPresent(System.Windows.DataFormats.UnicodeText) && d.GetData(System.Windows.DataFormats.UnicodeText) is string t && !string.IsNullOrWhiteSpace(t)) return new() { Text = t };
        if (d.GetDataPresent(System.Windows.DataFormats.Bitmap) && System.Windows.Clipboard.GetImage() is { } img)
        {
            // Screenshots haben oft einen kaputten Alphakanal, darum ohne Transparenz ablegen.
            var solid = new WriteableBitmap(new FormatConvertedBitmap(img, PixelFormats.Bgr32, null, 0));
            solid.Freeze();
            return new() { Image = solid };
        }
        return null;
    }

    public void Add(ClipItem item)
    {
        if (Items.FirstOrDefault(item.SameAs) is { } old) Items.Remove(old);
        Items.Insert(0, item);
        foreach (var i in Items.Where(i => i.Image != null).Skip(MaxImages).ToList()) Items.Remove(i);
        while (Items.Count > MaxItems) Items.RemoveAt(Items.Count - 1);
    }

    public static async Task<bool> CopyAsync(System.Windows.DataObject data)
    {
        for (var i = 0; i < 5; i++)
        {
            try { System.Windows.Clipboard.SetDataObject(data, true); return true; }
            catch (System.Runtime.InteropServices.ExternalException) { await Task.Delay(60); }
        }
        return false;
    }
}

// ---------- Fokus-Timer ----------

public sealed class FocusTimer
{
    readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    DateTime _end;
    TimeSpan _left;

    public event Action? Changed;
    public event Action? Finished;
    public TimeSpan Total { get; private set; }
    public bool Running => _tick.IsEnabled;
    public TimeSpan Left => !Running ? _left : _end > DateTime.UtcNow ? _end - DateTime.UtcNow : TimeSpan.Zero;
    public bool Active => Running || _left < Total;

    public FocusTimer(TimeSpan total)
    {
        Total = _left = total;
        _tick.Tick += (_, _) =>
        {
            if (Left > TimeSpan.Zero) { Changed?.Invoke(); return; }
            _tick.Stop();
            _left = Total;
            Changed?.Invoke();
            Finished?.Invoke();
        };
    }

    public void Set(TimeSpan total) { _tick.Stop(); Total = _left = total; Changed?.Invoke(); }
    public void Reset() => Set(Total);
    public void Toggle()
    {
        if (Running) { _left = Left; _tick.Stop(); }
        else { _end = DateTime.UtcNow + _left; _tick.Start(); }
        Changed?.Invoke();
    }

    /// <summary>Aufgerundet, damit 25:00 beim Start auch 25:00 zeigt.</summary>
    public string Text
    {
        get { var s = (int)Math.Ceiling(Left.TotalSeconds); return $"{s / 60:00}:{s % 60:00}"; }
    }
}
