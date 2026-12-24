using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Tmds.DBus.Protocol;

namespace Notch;

/// <summary>Linux über X11, MPRIS und PulseAudio oder PipeWire. Unter Wayland sieht Notch die Maus nur über eigenen Fenstern.</summary>
internal sealed unsafe class LinuxPlatform : UnixPlatform
{
    readonly DispatcherTimer _light = new() { Interval = TimeSpan.FromMilliseconds(400) };
    IntPtr _x;
    nuint _root, _window, _before;
    int _fixes = -1;
    bool _volumeKeys, _typing;
    readonly Dictionary<uint, Hotkey> _keys = [];

    public override Volume Volume { get; } = new LinuxVolume();
    public override MediaService Media { get; } = new LinuxMedia();

    // ---------- Fenster ----------

    public override void Attach(Window window)
    {
        _light.Tick += (_, _) => { if (Backlight() is { } percent) OnBrightness(percent); };
        _light.Start();
        _x = X11.XOpenDisplay(IntPtr.Zero);
        if (_x == IntPtr.Zero) return;
        _root = X11.XDefaultRootWindow(_x);
        _window = (nuint)(window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero);
        if (X11.XFixesQueryExtension(_x, out _fixes, out _) != 0) X11.XFixesSelectSelectionInput(_x, _root, X11.XInternAtom(_x, "CLIPBOARD", 0), 1);
        else _fixes = -1;
        Grab(0x76, 4 | 8, Hotkey.Clipboard, true);
        X11.XFlush(_x);
    }

    public override void Detach()
    {
        _light.Stop();
        if (_x != IntPtr.Zero) X11.XCloseDisplay(_x);
        _x = IntPtr.Zero;
    }

    /// <summary>Unter der Leiste des Desktops, falls sie oben liegt.</summary>
    public override void Place(Window window)
    {
        if ((window.Screens.Primary ?? window.Screens.All.FirstOrDefault()) is not { } s) return;
        window.Position = new(s.Bounds.X + (int)Math.Round((s.Bounds.Width - window.Width * window.DesktopScaling) / 2), s.WorkingArea.Y);
    }

    public override (Point At, bool Down) Pointer(Window window)
    {
        if (_x == IntPtr.Zero || X11.XQueryPointer(_x, _root, out _, out _, out var x, out var y, out _, out _, out var mask) == 0) return (new(-1, -1), false);
        return (window.PointToClient(new(x, y)), (mask & 0x100) != 0);
    }

    public override void SetInputArea(Window window, Rect area)
    {
        if (_x == IntPtr.Zero) return;
        var px = PixelRect.FromRect(area, window.RenderScaling);
        var r = new X11.Rectangle { X = (short)px.X, Y = (short)px.Y, Width = (ushort)px.Width, Height = (ushort)px.Height };
        X11.XShapeCombineRectangles(_x, _window, 2, 0, 0, &r, 1, 0, 0);
        X11.XFlush(_x);
    }

    public override bool FullscreenApp
    {
        get
        {
            if (_x == IntPtr.Zero || X11.Property(_x, _root, X11.XInternAtom(_x, "_NET_ACTIVE_WINDOW", 0)) is not [var active, ..] || active == 0 || active == _window) return false;
            return X11.Property(_x, active, X11.XInternAtom(_x, "_NET_WM_STATE", 0)).Contains(X11.XInternAtom(_x, "_NET_WM_STATE_FULLSCREEN", 0));
        }
    }

    /// <summary>Fenster dieser Art bekommen den Fokus nicht von selbst.</summary>
    public override void SetTyping(Window window, bool on, bool giveBack)
    {
        if (_x == IntPtr.Zero) { base.SetTyping(window, on, giveBack); return; }
        if (on && !_typing) X11.XGetInputFocus(_x, out _before, out _);
        _typing = on;
        if (on) { window.Activate(); X11.XSetInputFocus(_x, _window, 2, 0); }
        else if (giveBack && _before > 1 && _before != _window) X11.XSetInputFocus(_x, _before, 2, 0);
        X11.XFlush(_x);
    }

    // ---------- Tasten ----------

    /// <summary>Hat der Desktop eine Taste schon belegt, lehnt X11 ab und sie bleibt bei ihm.</summary>
    void Grab(nuint symbol, uint modifiers, Hotkey key, bool on)
    {
        var code = X11.XKeysymToKeycode(_x, symbol);
        if (code == 0) return;
        if (on) _keys[code] = key; else _keys.Remove(code);
        // Feststelltaste und Num-Lock zählen für X11 als Umschalter.
        foreach (var locks in new uint[] { 0, 2, 16, 18 })
            if (on) X11.XGrabKey(_x, code, modifiers | locks, _root, 0, 1, 1); else X11.XUngrabKey(_x, code, modifiers | locks, _root);
    }

    public override void GrabVolumeKeys(bool on)
    {
        if (_x == IntPtr.Zero || on == _volumeKeys) return;
        _volumeKeys = on;
        Grab(0x1008FF12, 0, Hotkey.Mute, on);
        Grab(0x1008FF11, 0, Hotkey.VolumeDown, on);
        Grab(0x1008FF13, 0, Hotkey.VolumeUp, on);
        X11.XFlush(_x);
    }

    void ReadEvents()
    {
        var e = stackalloc byte[192];
        while (X11.XPending(_x) > 0)
        {
            X11.XNextEvent(_x, e);
            var type = *(int*)e;
            if (type == 2 && _keys.TryGetValue(((X11.KeyEvent*)e)->KeyCode, out var key)) OnHotkey(key);
            else if (_fixes >= 0 && type == _fixes) OnClipboard();
        }
    }

    public override void SendPaste()
    {
        if (_x == IntPtr.Zero) return;
        uint control = X11.XKeysymToKeycode(_x, 0xFFE3), v = X11.XKeysymToKeycode(_x, 0x76);
        foreach (var (code, press) in new[] { (control, 1), (v, 1), (v, 0), (control, 0) }) X11.XTestFakeKeyEvent(_x, code, press, 0);
        X11.XFlush(_x);
    }

    public override IReadOnlyList<string> PrivateFormats => ["x-kde-passwordManagerHint"];

    // ---------- Zustand ----------

    /// <summary>Wird alle 50 ms gelesen, darum holt der Aufruf auch gleich die wartenden Meldungen von X11 ab.</summary>
    public override bool CapsLock
    {
        get
        {
            if (_x == IntPtr.Zero) return false;
            ReadEvents();
            return X11.XkbGetIndicatorState(_x, 0x100, out var state) == 0 && (state & 1) != 0;
        }
    }

    static string Read(string path) { try { return File.ReadAllText(path).Trim(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; } }
    static double Number(string path) => double.TryParse(Read(path), out var n) ? n : 0;

    public override Power Power
    {
        get
        {
            const string root = "/sys/class/power_supply";
            if (!Directory.Exists(root)) return default;
            foreach (var b in Directory.GetDirectories(root))
            {
                // Mäuse und Kopfhörer melden sich hier auch, mit «Device».
                if (Read($"{b}/type") != "Battery" || Read($"{b}/scope") == "Device") continue;
                var plugged = Read($"{b}/status") != "Discharging";
                var (left, use) = (Number($"{b}/energy_now"), Number($"{b}/power_now"));
                if (left <= 0 || use <= 0) (left, use) = (Number($"{b}/charge_now"), Number($"{b}/current_now"));
                return new(true, Math.Clamp(Number($"{b}/capacity") / 100, 0, 1), plugged, false, !plugged && left > 0 && use > 0 ? TimeSpan.FromHours(Math.Min(left / use, 99)) : TimeSpan.Zero);
            }
            return default;
        }
    }

    static int? Backlight()
    {
        const string root = "/sys/class/backlight";
        if (!Directory.Exists(root) || Directory.GetDirectories(root).FirstOrDefault() is not { } b) return null;
        return Number($"{b}/max_brightness") is > 0 and var max ? (int)Math.Round(Number($"{b}/brightness") / max * 100) : null;
    }

    public override (ulong Idle, ulong Total) CpuTimes => ParseCpu(Read("/proc/stat"));
    public override ulong CpuTick => 10;
    public override double MemoryLoad => ParseMemory(Read("/proc/meminfo"));

    internal static (ulong Idle, ulong Total) ParseCpu(string stat)
    {
        // user nice system idle iowait irq softirq steal; guest steckt schon in user.
        var t = stat.Split('\n')[0].Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Take(8).Select(x => ulong.TryParse(x, out var n) ? n : 0).ToArray();
        return t.Length < 5 ? default : (t[3] + t[4], t.Aggregate(0UL, (a, b) => a + b));
    }

    internal static double ParseMemory(string info)
    {
        double Of(string key) => Regex.Match(info, $@"^{key}:\s+(\d+)", RegexOptions.Multiline) is { Success: true } m ? double.Parse(m.Groups[1].Value) : 0;
        return Of("MemTotal") is > 0 and var all ? Math.Clamp(1 - Of("MemAvailable") / all, 0, 1) : 0;
    }

    public override void Beep() => Tool.Start("canberra-gtk-play", ["-i", "complete"]);

    // ---------- Dateien und Apps ----------

    static string[] DataFolders => new[] { Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } h ? h : $"{Home}/.local/share" }
        .Concat((Environment.GetEnvironmentVariable("XDG_DATA_DIRS") is { Length: > 0 } d ? d : "/usr/local/share:/usr/share").Split(':'))
        .Concat([$"{Home}/.local/share/flatpak/exports/share", "/var/lib/flatpak/exports/share", "/var/lib/snapd/desktop"]).Distinct().ToArray();

    public override Task<List<AppEntry>> AppsAsync() => Task.Run(() =>
    {
        var seen = new Dictionary<string, AppEntry?>();
        foreach (var folder in DataFolders.Select(d => Path.Combine(d, "applications")).Where(Directory.Exists))
            foreach (var f in Directory.EnumerateFiles(folder, "*.desktop", SearchOption.AllDirectories))
                // Der eigene Ordner kommt zuerst und überdeckt gleichnamige Einträge des Systems.
                if (!seen.ContainsKey(Path.GetFileName(f))) seen[Path.GetFileName(f)] = ParseDesktop(Read(f), Lang.Code) is { } e && AppEntry.IsApp(f, e.Name) ? new(f, e.Name) : null;
        return seen.Values.OfType<AppEntry>().ToList();
    });

    /// <summary>Name und Symbol eines Startmenü-Eintrags, sonst nichts, wenn er dort nicht erscheinen soll.</summary>
    internal static (string Name, string Icon)? ParseDesktop(string text, string language)
    {
        var keys = new Dictionary<string, string>();
        foreach (var line in text.Split('\n').SkipWhile(l => l.Trim() != "[Desktop Entry]").Skip(1).TakeWhile(l => !l.StartsWith('[')))
            if (line.IndexOf('=') is > 0 and var i) keys.TryAdd(line[..i].Trim(), line[(i + 1)..].Trim());
        if (keys.GetValueOrDefault("Type") != "Application" || keys.GetValueOrDefault("NoDisplay") == "true" || keys.GetValueOrDefault("Hidden") == "true") return null;
        var name = keys.GetValueOrDefault($"Name[{language}]") ?? keys.GetValueOrDefault("Name");
        return string.IsNullOrEmpty(name) ? null : (name, keys.GetValueOrDefault("Icon") ?? "");
    }

    /// <summary>Nur Bilder mit Bildpunkten. Gibt es das Symbol bloss als SVG, zeigt die Kachel ein neutrales.</summary>
    public override Bitmap? AppIcon(string id, int px)
    {
        if (ParseDesktop(Read(id), "") is not { Icon: { Length: > 0 } icon }) return null;
        var files = icon.StartsWith('/') ? [icon] : DataFolders.SelectMany(d => new[] { 128, 256, 96, 512, 64, 48 }.Select(s => $"{d}/icons/hicolor/{s}x{s}/apps/{icon}.png").Append($"{d}/pixmaps/{icon}.png"));
        return files.FirstOrDefault(File.Exists) is { } file ? Thumbnail(file, px) : null;
    }

    public override void Launch(AppEntry app) { if (!Tool.Start("gio", ["launch", app.Id])) Tool.Start("gtk-launch", [Path.GetFileNameWithoutExtension(app.Id)]); }
    public override void Open(string path) { if (path == TaskManager) Tool.Start(path, []); else Tool.Start("xdg-open", [path]); }
    public override string? TaskManager => new[] { "gnome-system-monitor", "plasma-systemmonitor", "resources", "missioncenter", "xfce4-taskmanager", "mate-system-monitor" }.Select(n => "/usr/bin/" + n).FirstOrDefault(File.Exists);

    public override void OpenTerminal(string folder, string cli, IReadOnlyList<string> arguments)
    {
        var command = arguments.Prepend(cli).ToArray();
        foreach (var (name, before) in new (string, string[])[] { ("gnome-terminal", ["--"]), ("ptyxis", ["--"]), ("konsole", ["-e"]), ("kitty", []), ("alacritty", ["-e"]), ("xfce4-terminal", ["-x"]), ("x-terminal-emulator", ["-e"]), ("xterm", ["-e"]) })
            if (File.Exists("/usr/bin/" + name) && Tool.Start("/usr/bin/" + name, [.. before, .. command], folder)) return;
    }

    static string Entry => Path.Combine(Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } c ? c : $"{Home}/.config", "autostart", "notch.desktop");

    /// <summary>Gilt nur, wenn der Eintrag auf genau diese Datei zeigt.</summary>
    public override bool Autostart
    {
        get => File.Exists(Entry) && File.ReadAllText(Entry).Contains($"Exec=\"{Environment.ProcessPath}\"");
        set
        {
            if (!value) { File.Delete(Entry); return; }
            Directory.CreateDirectory(Path.GetDirectoryName(Entry)!);
            File.WriteAllText(Entry, $"[Desktop Entry]\nType=Application\nName=Notch\nExec=\"{Environment.ProcessPath}\"\n");
        }
    }
}

/// <summary>«pactl» gibt es mit PulseAudio und mit PipeWire. Es meldet Änderungen selbst, abgefragt wird nur dann.</summary>
internal sealed class LinuxVolume : Volume
{
    internal readonly record struct State(int Percent, bool Muted, string Sink, string Name);
    State? _now, _shown;
    bool _started, _asked, _busy, _again;

    /// <summary>Bis zur ersten Antwort gilt der Ton als vorhanden, wenn es «pactl» gibt.</summary>
    public override bool Available => _now != null || !_asked && File.Exists("/usr/bin/pactl");

    public override Change Sample()
    {
        if (!_started)
        {
            _started = true;
            Tool.Follow("pactl", ["subscribe"], line => { if (line.Contains("on sink #") || line.Contains("on server")) Refresh(); });
            Refresh();
        }
        if (_now is not { } now || now == _shown) return Change.None;
        // Der erste Stand ist keine Änderung, die eine Anzeige braucht.
        var change = _shown is not { } shown ? Change.None : now.Sink != shown.Sink ? Change.Device : Change.Level;
        (_shown, Percent, Muted, Device) = (now, now.Percent, now.Muted, now.Name);
        return change;
    }

    async void Refresh()
    {
        if (_busy) { _again = true; return; }
        _busy = true;
        do { _again = false; _now = Parse((await Tool.Output("pactl", "get-default-sink")).Trim(), await Tool.Output("pactl", "list", "sinks")); } while (_again);
        _busy = false;
        _asked = true;
    }

    internal static State? Parse(string sink, string list)
    {
        if (sink == "") return null;
        foreach (var block in Regex.Split(list, @"^Sink #", RegexOptions.Multiline))
        {
            if (Get(@"^\s*Name: (.+)$") != sink || Get(@"^\s*Volume:.*?(\d+)%") is not { } percent) continue;
            return new(int.Parse(percent), Get(@"^\s*Mute: (\w+)") == "yes", sink, Get(@"^\s*Description: (.+)$") ?? sink);
            string? Get(string pattern) => Regex.Match(block, pattern, RegexOptions.Multiline) is { Success: true } m ? m.Groups[1].Value.Trim() : null;
        }
        return null;
    }

    public override void Step(int direction)
    {
        if (!Available) return;
        Tool.Start("pactl", ["set-sink-volume", "@DEFAULT_SINK@", Next(Math.Min(100, Percent), direction) + "%"]);
        if (direction > 0 && Muted) Tool.Start("pactl", ["set-sink-mute", "@DEFAULT_SINK@", "0"]);
    }

    public override void ToggleMute() { if (Available) Tool.Start("pactl", ["set-sink-mute", "@DEFAULT_SINK@", "toggle"]); }
}

/// <summary>MPRIS: So melden sich unter Linux Spotify, Browser und fast alle Player.</summary>
internal sealed class LinuxMedia : MediaService
{
    const string Prefix = "org.mpris.MediaPlayer2.", Object = "/org/mpris/MediaPlayer2", Interface = "org.mpris.MediaPlayer2.Player";
    readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(1) };
    DBusConnection? _bus;
    string _player = "", _track = "", _id = "";
    bool _busy;

    public override async Task StartAsync()
    {
        try
        {
            if (DBusAddress.Session is not { } address) return;
            _bus = new(address);
            await _bus.ConnectAsync();
        }
        catch (Exception e) { Log.Write("D-Bus", e); _bus = null; return; }
        _poll.Tick += async (_, _) =>
        {
            if (_busy) return;
            _busy = true;
            try { await Poll(); } catch (Exception e) { Log.Write("Wiedergabe lesen", e); _poll.Interval = TimeSpan.FromSeconds(10); }
            _busy = false;
        };
        _poll.Start();
    }

    async Task Poll()
    {
        (string Name, Dictionary<string, VariantValue> P)? best = null;
        foreach (var name in (await _bus!.ListServicesAsync()).Where(n => n.StartsWith(Prefix)).OrderBy(n => n != _player))
        {
            Dictionary<string, VariantValue> p;
            try { p = await _bus.CallMethodAsync(All(name), static (Message m, object? _) => m.GetBodyReader().ReadDictionaryOfStringToVariantValue(), null); }
            catch (DBusErrorReplyException) { continue; } // Der Player hat sich gerade verabschiedet.
            if (Text(p, "PlaybackStatus") == "Playing") { best = (name, p); break; }
            if (best == null && Text(p, "PlaybackStatus") == "Paused") best = (name, p);
        }
        if (best is not { } b) { if (HasMedia) { Clear(); _track = ""; RaiseChanged(); } return; }

        var data = b.P.TryGetValue("Metadata", out var raw) && raw.Type == VariantValueType.Dictionary ? raw.GetDictionary<string, VariantValue>() : [];
        var (title, artist, playing) = (Text(data, "xesam:title"), Text(data, "xesam:artist"), Text(b.P, "PlaybackStatus") == "Playing");
        var (length, position) = (Micro(data, "mpris:length"), Micro(b.P, "Position"));
        var track = $"{b.Name}|{title}|{artist}";
        var (changed, first) = (track != _track, _track == "");
        if (!changed && playing == IsPlaying && length == Duration && Math.Abs((position - Position).TotalSeconds) < 1.5) return;
        (_player, _track, _id) = (b.Name, track, Text(data, "mpris:trackid"));
        (HasMedia, IsPlaying, Title, Artist, Duration) = (true, playing, title, artist, length);
        CanSeek = _id != "" && length > TimeSpan.Zero && b.P.TryGetValue("CanSeek", out var seek) && seek.Type == VariantValueType.Bool && seek.GetBool();
        SetPosition(position, DateTimeOffset.UtcNow);
        if (changed) (Cover, Accent) = (null, DefaultAccent);
        RaiseChanged();
        if (!changed) return;
        if (!first && playing) RaiseTrack();
        using var picture = await Tool.Picture(Text(data, "mpris:artUrl"));
        if (picture == null || track != _track) return;
        SetCover(picture);
        RaiseChanged();
    }

    static string Text(Dictionary<string, VariantValue> d, string key) => !d.TryGetValue(key, out var v) ? "" : v.Type switch
    {
        VariantValueType.String => v.GetString(),
        VariantValueType.ObjectPath => v.GetObjectPathAsString(),
        VariantValueType.Array when v.Count > 0 && v.GetItem(0).Type == VariantValueType.String => string.Join(", ", Enumerable.Range(0, v.Count).Select(i => v.GetItem(i).GetString())),
        _ => ""
    };

    /// <summary>Manche Player nehmen es mit dem Zahlentyp nicht genau.</summary>
    static TimeSpan Micro(Dictionary<string, VariantValue> d, string key) => !d.TryGetValue(key, out var v) ? TimeSpan.Zero : TimeSpan.FromMicroseconds(v.Type switch
    {
        VariantValueType.Int64 => v.GetInt64(), VariantValueType.UInt64 => v.GetUInt64(), VariantValueType.Int32 => v.GetInt32(), VariantValueType.UInt32 => v.GetUInt32(), VariantValueType.Double => v.GetDouble(), _ => 0
    });

    MessageBuffer All(string player)
    {
        using var w = _bus!.GetMessageWriter();
        w.WriteMethodCallHeader(player, Object, "org.freedesktop.DBus.Properties", "GetAll", "s", MessageFlags.None);
        w.WriteString(Interface);
        return w.CreateMessage();
    }

    async void Call(string method, TimeSpan? to = null)
    {
        if (_bus == null || _player == "") return;
        try { await _bus.CallMethodAsync(Message()); }
        catch (Exception e) { Log.Write("Player steuern", e); }

        MessageBuffer Message()
        {
            using var w = _bus.GetMessageWriter();
            w.WriteMethodCallHeader(_player, Object, Interface, method, to == null ? null : "ox", MessageFlags.None);
            if (to is { } t) { w.WriteObjectPath(_id); w.WriteInt64((long)t.TotalMicroseconds); }
            return w.CreateMessage();
        }
    }

    public override void PlayPause() => Call("PlayPause");
    public override void Next() => Call("Next");
    public override void Previous() => Call("Previous");
    protected override void SeekCore(TimeSpan to) { if (_id != "") Call("SetPosition", to); }
}
