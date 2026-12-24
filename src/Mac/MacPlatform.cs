using System.Security;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Notch;

/// <summary>
/// macOS. Im Vollbild blendet das System die Notch selbst aus, weil sie nur auf den normalen Schreibtischen erscheint.
/// Die eigene Lautstärkeanzeige von macOS lässt sich nicht unterdrücken und die Helligkeit nicht offiziell abfragen.
/// </summary>
internal sealed class MacPlatform : UnixPlatform
{
    readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(500) };
    IntPtr _window, _before;
    nint _copies;
    Rect _area;
    bool _through;

    public override Volume Volume { get; } = new MacVolume();
    public override MediaService Media { get; } = new MacMedia();

    // ---------- Fenster ----------

    public override void Attach(Window window)
    {
        _window = (window.TryGetPlatformHandle() as IMacOSTopLevelPlatformHandle)?.NSWindow ?? IntPtr.Zero;
        if (_window == IntPtr.Zero) return;
        // Auf allen Schreibtischen, nicht bei Mission Control und nicht im Fensterwechsel.
        Mac.Send(_window, "setCollectionBehavior:", 1 | 16 | 64);
        Mac.Set(_window, "setHasShadow:", false);
        KeepOnTop();
        if (!Mac.OnClipboardKey(() => OnHotkey(Hotkey.Clipboard))) Log.Write("Tastenkürzel ⌃⌥V ist bereits belegt", new InvalidOperationException());
        _copies = Copies;
        _watch.Tick += (_, _) => Watch();
        _watch.Start();
    }

    public override void Detach() => _watch.Stop();

    void Watch()
    {
        Mac.Pool(() =>
        {
            var front = Mac.Send(Mac.Send(Mac.Class("NSWorkspace"), "sharedWorkspace"), "frontmostApplication");
            if (front != IntPtr.Zero && (int)Mac.Send(front, "processIdentifier") != Environment.ProcessId && front != _before)
            {
                if (_before != IntPtr.Zero) Mac.Send(_before, "release");
                _before = Mac.Send(front, "retain");
            }
            return 0;
        });
        if (Copies is var now && now != _copies) { _copies = now; OnClipboard(); }
    }

    static nint Copies => Mac.Pool(() => Mac.Send(Mac.Send(Mac.Class("NSPasteboard"), "generalPasteboard"), "changeCount"));

    public override void Place(Window window)
    {
        if (_window == IntPtr.Zero) return;
        // Cocoa zählt von unten links, die Oberkante des Hauptbildschirms liegt also auf seiner Höhe.
        var screen = Mac.MainDisplay;
        Mac.Set(_window, "setFrameTopLeftPoint:", new Mac.CGPoint { X = Left(window), Y = screen.Height });
    }

    static double Left(Window window) => Math.Round((Mac.MainDisplay.Width - window.Width) / 2);

    /// <summary>Über der Menüleiste.</summary>
    public override void KeepOnTop() { if (_window != IntPtr.Zero && Mac.Send(_window, "level") != 26) Mac.Send(_window, "setLevel:", 26); }

    public override void SetInputArea(Window window, Rect area) => _area = area;

    public override (Point At, bool Down) Pointer(Window window)
    {
        var (m, down) = (Mac.Mouse, Mac.ButtonDown);
        var at = new Point(m.X - Left(window), m.Y);
        // Ein Fenster nimmt hier entweder überall Klicks an oder nirgends. Darum entscheidet, wo die Maus gerade ist.
        var through = !_area.Contains(at);
        if (_window != IntPtr.Zero && through != _through && !(down && through)) { _through = through; Mac.Set(_window, "setIgnoresMouseEvents:", through); }
        return (at, down);
    }

    public override void SetTyping(Window window, bool on, bool giveBack)
    {
        if (on) window.Activate();
        else if (giveBack) Return();
    }

    void Return() { if (_before != IntPtr.Zero) Mac.Send(_before, "activateWithOptions:", 2); }

    public override Size Cutout
    {
        get
        {
            // Kameras im Bildschirm haben nur Macs mit Apple-Chip.
            if (System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture != System.Runtime.InteropServices.Architecture.Arm64) return default;
            return Mac.Pool(() =>
            {
                var screen = Mac.Send(Mac.Send(Mac.Class("NSScreen"), "screens"), "firstObject");
                if (screen == IntPtr.Zero || !Mac.Knows(screen, "auxiliaryTopLeftArea")) return default;
                var (insets, left, right) = (Mac.Rect(screen, "safeAreaInsets"), Mac.Rect(screen, "auxiliaryTopLeftArea"), Mac.Rect(screen, "auxiliaryTopRightArea"));
                return insets.X <= 0 || right.Width <= 0 ? default : new Size(right.X - left.X - left.Width, insets.X); // Das erste Mass ist «oben».
            });
        }
    }

    public override bool Animations => !Mac.Is(Mac.Send(Mac.Class("NSWorkspace"), "sharedWorkspace"), "accessibilityDisplayShouldReduceMotion");

    // ---------- Tasten und Zustand ----------

    public override string ClipboardKeys => "⌃⌥V";
    public override IReadOnlyList<string> PrivateFormats => ["org.nspasteboard.ConcealedType", "org.nspasteboard.TransientType"];
    public override async void SendPaste() { Return(); await Task.Delay(150); Mac.Paste(); }
    public override bool CapsLock => Mac.CapsLock;
    public override Power Power => Mac.Pool(Mac.Power);
    public override (ulong Idle, ulong Total) CpuTimes => Mac.CpuTimes();
    public override ulong CpuTick => 10;
    public override double MemoryLoad => Mac.MemoryLoad();
    public override void Beep() => Mac.NSBeep();

    // ---------- Dateien und Apps ----------

    public override Bitmap? Thumbnail(string path, int px) => base.Thumbnail(path, px) ?? AppIcon(path, px);

    /// <summary>Das Symbol aus dem Finder.</summary>
    public override Bitmap? AppIcon(string id, int px) => Mac.Pool(() =>
    {
        var path = Mac.Text(id);
        try
        {
            var image = Mac.Send(Mac.Send(Mac.Class("NSWorkspace"), "sharedWorkspace"), "iconForFile:", path);
            var all = image == IntPtr.Zero ? IntPtr.Zero : Mac.Send(Mac.Class("NSBitmapImageRep"), "imageRepsWithData:", Mac.Send(image, "TIFFRepresentation"));
            var (best, width) = (IntPtr.Zero, 0);
            for (nint i = 0, n = all == IntPtr.Zero ? 0 : Mac.Send(all, "count"); i < n; i++)
            {
                var rep = Mac.Send(all, "objectAtIndex:", i);
                var w = (int)Mac.Send(rep, "pixelsWide");
                // Die kleinste Grösse, die reicht, sonst die grösste.
                if (width < px ? w > width : w >= px && w < width) (best, width) = (rep, w);
            }
            if (best == IntPtr.Zero) return null;
            var png = Mac.Send(best, "representationUsingType:properties:", 4, Mac.Send(Mac.Class("NSDictionary"), "dictionary"));
            if (png == IntPtr.Zero) return null;
            var data = new byte[(int)Mac.Send(png, "length")];
            System.Runtime.InteropServices.Marshal.Copy(Mac.Send(png, "bytes"), data, 0, data.Length);
            return Bitmap.DecodeToWidth(new MemoryStream(data), px);
        }
        finally { Mac.CFRelease(path); }
    });

    public override Task<List<AppEntry>> AppsAsync() => Task.Run(() =>
    {
        var list = new List<AppEntry>();
        foreach (var root in new[] { "/Applications", "/System/Applications", $"{Home}/Applications" }) Collect(root, 2);
        return list;

        void Collect(string folder, int deep)
        {
            try
            {
                foreach (var d in Directory.EnumerateDirectories(folder))
                    if (!d.EndsWith(".app")) { if (deep > 1) Collect(d, deep - 1); }
                    else if (Path.GetFileNameWithoutExtension(d) is var name && AppEntry.IsApp(d, name)) list.Add(new(d, name));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    });

    public override void Launch(AppEntry app) => Open(app.Id);
    public override void Open(string path) => Tool.Start("/usr/bin/open", [path]);
    public override string? PowerSettings => "x-apple.systempreferences:com.apple.preference.battery";
    public override string? TaskManager => "/System/Applications/Utilities/Activity Monitor.app";

    /// <summary>Eine .command-Datei öffnet sich im Terminal, ohne dass Notch es fernsteuern darf.</summary>
    public override void OpenTerminal(string folder, string cli, IReadOnlyList<string> arguments)
    {
        var file = Path.Combine(Path.GetTempPath(), $"notch-{Guid.NewGuid():N}.command");
        File.WriteAllText(file, $"#!/bin/sh\nrm -f \"$0\"\ncd {Quote(folder)}\nexec {string.Join(' ', arguments.Prepend(cli).Select(Quote))}\n");
#pragma warning disable CA1416 // Läuft nur auf dem Mac.
        File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
#pragma warning restore CA1416
        Open(file);
    }

    static string Agent => $"{Home}/Library/LaunchAgents/notch.autostart.plist";
    static string Entry => $"<string>{SecurityElement.Escape(Environment.ProcessPath)}</string>";

    /// <summary>Gilt nur, wenn der Eintrag auf genau diese Datei zeigt.</summary>
    public override bool Autostart
    {
        get => File.Exists(Agent) && File.ReadAllText(Agent).Contains(Entry);
        set
        {
            if (!value) { File.Delete(Agent); return; }
            Directory.CreateDirectory(Path.GetDirectoryName(Agent)!);
            File.WriteAllText(Agent, $"""
                <?xml version="1.0" encoding="UTF-8"?>
                <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
                <plist version="1.0"><dict>
                  <key>Label</key><string>notch.autostart</string>
                  <key>ProgramArguments</key><array>{Entry}</array>
                  <key>RunAtLoad</key><true/>
                </dict></plist>
                """);
        }
    }
}

internal sealed class MacVolume : Volume
{
    uint _device;
    bool _known;

    public override bool Available => _device != 0;

    public override Change Sample()
    {
        var device = Mac.Speaker();
        // Manche Ausgänge, etwa HDMI, haben keinen eigenen Regler.
        if (device == 0 || !Mac.Get<float>(device, Mac.MainVolume, out var level)) { _device = 0; return Change.None; }
        var muted = Mac.Get<uint>(device, Mac.Mute, out var m) && m != 0;
        var percent = (int)Math.Round(level * 100);
        var change = device != _device ? Change.Device : percent != Percent || muted != Muted ? Change.Level : Change.None;
        if (device != _device) Device = Mac.NameOf(device) is { Length: > 0 } n ? n : T("Lautsprecher");
        (_device, Percent, Muted) = (device, percent, muted);
        if (_known) return change;
        _known = true;
        return Change.Device;
    }

    public override void Step(int direction)
    {
        if (!Available) return;
        Mac.Put(_device, Mac.MainVolume, Next(Percent, direction) / 100f);
        if (direction > 0 && Muted) Mac.Put(_device, Mac.Mute, 0u);
    }

    public override void ToggleMute() { if (Available) Mac.Put(_device, Mac.Mute, Muted ? 0u : 1u); }
}

/// <summary>
/// Spotify und Musik. Für andere Apps gibt es auf dem Mac keine offizielle Abfrage.
/// Ein mitlaufendes Skript fragt jede Sekunde und schreibt nur, wenn sich etwas ändert. Es startet keine App.
/// </summary>
internal sealed class MacMedia : MediaService
{
    const string Script = """
        ObjC.import('Foundation');
        const out = $.NSFileHandle.fileHandleWithStandardOutput;
        const say = s => out.writeData($(s + '\n').dataUsingEncoding(4));
        let last = '', at = 0, pos = 0, beat = 0;
        while (true) {
          let best = null;
          for (const name of ['Spotify', 'Music']) {
            try {
              const app = Application(name);
              if (!app.running()) continue;
              const state = app.playerState();
              if (state !== 'playing' && state !== 'paused') continue;
              if (best && (best.playing || state !== 'playing')) continue;
              const t = app.currentTrack, spotify = name === 'Spotify';
              best = { app: name, playing: state === 'playing', title: t.name(), artist: t.artist(), length: spotify ? t.duration() / 1000 : t.duration(), position: app.playerPosition(), cover: spotify ? t.artworkUrl() : '' };
            } catch (e) { }
          }
          const now = Date.now() / 1000, key = best ? JSON.stringify([best.app, best.playing, best.title, best.artist, best.cover]) : '';
          const expected = pos + (best && best.playing ? now - at : 0);
          if (key !== last || best && Math.abs(best.position - expected) > 1.5) { say(best ? JSON.stringify(best) : '{}'); last = key; at = now; pos = best ? best.position : 0; }
          else if (++beat % 10 === 0) say('');
          delay(1);
        }
        """;

    string _app = "", _track = "";

    public override Task StartAsync()
    {
        Tool.Follow("/usr/bin/osascript", ["-l", "JavaScript", "-e", Script], Read);
        return Task.CompletedTask;
    }

    async void Read(string line)
    {
        try
        {
            using var json = JsonDocument.Parse(line);
            var r = json.RootElement;
            if (!r.TryGetProperty("app", out var app)) { Clear(); _track = ""; RaiseChanged(); return; }
            _app = app.GetString()!;
            (HasMedia, CanSeek, IsPlaying) = (true, true, r.GetProperty("playing").GetBoolean());
            (Title, Artist) = (r.GetProperty("title").GetString() ?? "", r.GetProperty("artist").GetString() ?? "");
            Duration = TimeSpan.FromSeconds(r.GetProperty("length").GetDouble());
            SetPosition(TimeSpan.FromSeconds(r.GetProperty("position").GetDouble()), DateTimeOffset.UtcNow);
            var track = $"{_app}|{Title}|{Artist}";
            var changed = track != _track;
            var first = _track == "";
            _track = track;
            if (changed) (Cover, Accent) = (null, DefaultAccent);
            RaiseChanged();
            if (!changed) return;
            if (!first && IsPlaying) RaiseTrack();
            var address = r.GetProperty("cover").GetString();
            using var picture = _app == "Spotify" ? await Tool.Picture(address ?? "") : await FromMusic();
            if (picture == null || track != _track) return;
            SetCover(picture);
            RaiseChanged();
        }
        catch (Exception e) { Log.Write("Wiedergabe lesen", e); }
    }

    /// <summary>AppleScript gibt das Cover als «data tdtaFFD8…» aus.</summary>
    static async Task<Stream?> FromMusic()
    {
        var text = await Tool.Output("/usr/bin/osascript", "-e", "tell application \"Music\" to get raw data of artwork 1 of current track");
        var start = text.IndexOf("data ", StringComparison.Ordinal);
        if (start < 0) return null;
        var hex = new string(text[(start + 9)..].TakeWhile(Uri.IsHexDigit).ToArray());
        return hex.Length < 100 ? null : new MemoryStream(Convert.FromHexString(hex[..(hex.Length & ~1)]));
    }

    void Tell(string what) { if (_app != "") Tool.Start("/usr/bin/osascript", ["-e", $"tell application \"{_app}\" to {what}"]); }
    public override void PlayPause() => Tell("playpause");
    public override void Next() => Tell("next track");
    public override void Previous() => Tell("previous track");
    protected override void SeekCore(TimeSpan to) => Tell(FormattableString.Invariant($"set player position to {to.TotalSeconds:0.0}"));
}
