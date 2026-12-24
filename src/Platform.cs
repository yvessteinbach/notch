using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;

namespace Notch;

/// <summary>Stand der Stromversorgung. Ohne Akku ist <see cref="Battery"/> falsch.</summary>
internal readonly record struct Power(bool Battery, double Level, bool Plugged, bool Saver, TimeSpan Left);

internal enum Hotkey { Clipboard, Mute, VolumeDown, VolumeUp }

/// <summary>
/// Alles, was vom Betriebssystem kommt, an einem Ort. Was ein System nicht kann, behält den Standard von hier,
/// dann fehlt die Funktion einfach, statt zu stören.
/// </summary>
internal abstract class Platform
{
    public static Platform Current { get; } = Create();

    static Platform Create()
    {
#if WINDOWS_APP
        return new WindowsPlatform();
#else
        return OperatingSystem.IsMacOS() ? new MacPlatform() : OperatingSystem.IsLinux() ? new LinuxPlatform() : new BarePlatform();
#endif
    }

    // ---------- Fenster ----------

    /// <summary>Vor dem ersten Anzeigen.</summary>
    public virtual void Prepare(Window window) { }
    /// <summary>Nach dem ersten Anzeigen, wenn es das Fenster im System gibt.</summary>
    public virtual void Attach(Window window) { }
    public virtual void Detach() { }
    public abstract void Place(Window window);
    /// <summary>Mauszeiger in Koordinaten des Fensters und ob die linke Taste gedrückt ist.</summary>
    public abstract (Point At, bool Down) Pointer(Window window);
    /// <summary>Nur dieser Teil des Fensters nimmt Klicks an, der Rest lässt sie durch.</summary>
    public virtual void SetInputArea(Window window, Rect area) { }
    public virtual void KeepOnTop() { }
    /// <summary>Wird gerade ein Fenster verschoben statt einer Datei gezogen?</summary>
    public virtual bool MovingWindow => false;
    public virtual bool FullscreenApp => false;
    /// <summary>Zum Tippen darf die Notch den Fokus nehmen. Danach geht er an die App davor zurück, ausser <paramref name="giveBack"/> ist falsch.</summary>
    public virtual void SetTyping(Window window, bool on, bool giveBack) { if (on) window.Activate(); }
    /// <summary>Kameraaussparung am oberen Rand des Hauptbildschirms, sonst leer.</summary>
    public virtual Size Cutout => default;
    public virtual bool Animations => true;

    // ---------- Meldungen ----------

    public event Action? ClipboardChanged;
    public event Action<int>? BrightnessChanged;
    public event Action<Hotkey>? HotkeyPressed;
    protected void OnClipboard() => ClipboardChanged?.Invoke();
    protected void OnBrightness(int percent) => BrightnessChanged?.Invoke(percent);
    protected void OnHotkey(Hotkey key) => HotkeyPressed?.Invoke(key);

    /// <summary>Wie das Tastenkürzel für die Zwischenablage auf diesem System heisst.</summary>
    public virtual string ClipboardKeys => T("Strg+Alt+V");
    /// <summary>Fängt die Lautstärketasten ab, damit das System nicht zusätzlich seine eigene Anzeige einblendet.</summary>
    public virtual void GrabVolumeKeys(bool on) { }
    public virtual void SendPaste() { }
    /// <summary>Damit markieren Passwortmanager Inhalte, die niemand aufzeichnen soll.</summary>
    public virtual IReadOnlyList<string> PrivateFormats => [];

    // ---------- Zustand ----------

    public abstract Volume Volume { get; }
    public abstract MediaService Media { get; }
    public virtual bool CapsLock => false;
    public virtual Power Power => default;
    /// <summary>Leerlauf und Gesamtzeit aller Kerne in beliebiger Einheit.</summary>
    public virtual (ulong Idle, ulong Total) CpuTimes => default;
    /// <summary>So viel Rechenzeit muss zwischen zwei Messungen liegen, sonst sind sie zu ungenau.</summary>
    public virtual ulong CpuTick => 1;
    public virtual double MemoryLoad => 0;

    double _phase;
    /// <summary>Pegel der Tonausgabe. Wo er nicht messbar ist, eine ruhige Bewegung.</summary>
    public virtual double Peak() { _phase += 0.21; return 0.6 + 0.25 * Math.Sin(_phase) + 0.15 * Math.Sin(_phase * 2.7); }

    // ---------- Dateien und Apps ----------

    /// <summary>Vorschaubild oder Symbol einer Datei. Läuft im Hintergrund.</summary>
    public abstract Bitmap? Thumbnail(string path, int px);
    public abstract Task<List<AppEntry>> AppsAsync();
    /// <summary>Läuft im Hintergrund.</summary>
    public abstract Bitmap? AppIcon(string id, int px);
    public abstract void Launch(AppEntry app);
    public abstract void Open(string path);
    public virtual string? PowerSettings => null;
    public virtual string? TaskManager => null;
    public virtual void Beep() { }

    // ---------- CLIs ----------

    public virtual string[] CliNames(string name) => [name];
    public abstract IEnumerable<string> CliFolders { get; }
    public abstract void OpenTerminal(string folder, string cli, IReadOnlyList<string> arguments);

    public abstract bool Autostart { get; set; }
}

/// <summary>Wiedergabe, wie sie die Oberfläche sieht. Woher sie kommt, weiss die Plattform.</summary>
internal abstract class MediaService
{
    public static readonly Avalonia.Media.Color DefaultAccent = Avalonia.Media.Color.FromRgb(0xF2, 0xF2, 0xF2);

    public event Action? Changed;
    public event Action? TrackChanged;
    protected void RaiseChanged() => Changed?.Invoke();
    protected void RaiseTrack() => TrackChanged?.Invoke();

    public bool HasMedia { get; internal set; }
    public bool IsPlaying { get; internal set; }
    public string Title { get; internal set; } = "";
    public string Artist { get; internal set; } = "";
    public Bitmap? Cover { get; internal set; }
    public Avalonia.Media.Color Accent { get; internal set; } = DefaultAccent;
    public TimeSpan Duration { get; internal set; }
    public bool CanSeek { get; internal set; }

    TimeSpan _position;
    DateTimeOffset _positionAt = DateTimeOffset.UtcNow;

    public TimeSpan Position
    {
        get
        {
            var p = IsPlaying ? _position + (DateTimeOffset.UtcNow - _positionAt) : _position;
            return p < TimeSpan.Zero ? TimeSpan.Zero : Duration > TimeSpan.Zero && p > Duration ? Duration : p;
        }
        internal set => SetPosition(value, DateTimeOffset.UtcNow);
    }
    protected void SetPosition(TimeSpan value, DateTimeOffset at) => (_position, _positionAt) = (value, at);

    protected void SetCover(Stream image)
    {
        Cover = Bitmap.DecodeToHeight(image, 260);
        Accent = AccentOf(Cover);
    }

    protected void Clear()
    {
        HasMedia = IsPlaying = CanSeek = false;
        Title = Artist = "";
        Cover = null;
        Accent = DefaultAccent;
        Duration = TimeSpan.Zero;
    }

    public abstract Task StartAsync();
    public abstract void PlayPause();
    public abstract void Next();
    public abstract void Previous();
    public void Seek(TimeSpan to) { Position = to; SeekCore(to); }
    protected abstract void SeekCore(TimeSpan to);

    /// <summary>Kräftigste Farbe des Covers, hell genug für schwarzen Grund.</summary>
    internal static Avalonia.Media.Color AccentOf(Bitmap img)
    {
        using var small = img.CreateScaledBitmap(new(16, 16), BitmapInterpolationMode.MediumQuality);
        var px = Pixels.Of(small);
        double r = 0, g = 0, b = 0, sum = 0;
        for (var i = 0; i < px.Length; i += 4)
        {
            double max = Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])), min = Math.Min(px[i], Math.Min(px[i + 1], px[i + 2]));
            var weight = Math.Pow((max - min) / 255, 2) + 0.0005;
            b += px[i] * weight; g += px[i + 1] * weight; r += px[i + 2] * weight; sum += weight;
        }
        r /= sum; g /= sum; b /= sum;
        var peak = Math.Max(r, Math.Max(g, b));
        if (peak < 1) return DefaultAccent;
        var k = 235 / peak;
        // Etwas Weiss beimischen, damit dunkles Blau lesbar bleibt.
        byte Mix(double c) => (byte)Math.Clamp(c * k * 0.8 + 255 * 0.2, 0, 255);
        return Avalonia.Media.Color.FromRgb(Mix(r), Mix(g), Mix(b));
    }
}

/// <summary>Lautstärke des Standard-Lautsprechers. Folgt, wenn das System auf ein anderes Gerät wechselt.</summary>
internal abstract class Volume
{
    public enum Change { None, Level, Device }

    public abstract bool Available { get; }
    public int Percent { get; protected set; }
    public bool Muted { get; protected set; }
    public string Device { get; protected set; } = "";

    /// <summary>Liest den aktuellen Stand und sagt, was sich seit dem letzten Mal geändert hat. Läuft alle 50 ms, muss also schnell sein.</summary>
    public abstract Change Sample();
    public abstract void Step(int direction);
    public abstract void ToggleMute();

    internal static string Friendly(string kind, string name)
    {
        var builtIn = new[] { "Realtek", "High Definition", "Smart Sound", "Conexant", "Cirrus" }.Any(x => name.Contains(x, StringComparison.OrdinalIgnoreCase));
        return name != "" && !builtIn ? name : kind != "" ? kind : T("Lautsprecher");
    }

    /// <summary>Wie die Tasten von Windows: in Zweierschritten, lauter hebt die Stummschaltung auf.</summary>
    internal static int Next(int percent, int direction) => Math.Clamp((direction > 0 ? percent / 2 + 1 : (percent + 1) / 2 - 1) * 2, 0, 100);
}

internal static class Pixels
{
    static readonly Avalonia.Platform.PixelFormat Format = Avalonia.Platform.PixelFormat.Bgra8888;

    /// <summary>Kopie ohne Transparenz, unabhängig vom Original.</summary>
    public static WriteableBitmap Solid(Bitmap from)
    {
        var data = Of(from);
        for (var i = 3; i < data.Length; i += 4) data[i] = 255;
        return Make(data, from.PixelSize, Avalonia.Platform.AlphaFormat.Opaque);
    }

    public static unsafe WriteableBitmap Make(byte[] bgra, PixelSize size, Avalonia.Platform.AlphaFormat alpha)
    {
        fixed (byte* p = bgra) return new(Format, alpha, (IntPtr)p, size, new Vector(96, 96), size.Width * 4);
    }

    /// <summary>Alle Bildpunkte als BGRA.</summary>
    public static unsafe byte[] Of(Bitmap from)
    {
        var (w, h) = (from.PixelSize.Width, from.PixelSize.Height);
        using var copy = new WriteableBitmap(from.PixelSize, new Vector(96, 96), Format, from.AlphaFormat ?? Avalonia.Platform.AlphaFormat.Premul);
        var data = new byte[w * h * 4];
        using var fb = copy.Lock();
        from.CopyPixels(fb);
        for (var y = 0; y < h; y++) new ReadOnlySpan<byte>((byte*)fb.Address + y * fb.RowBytes, w * 4).CopyTo(data.AsSpan(y * w * 4));
        return data;
    }
}
