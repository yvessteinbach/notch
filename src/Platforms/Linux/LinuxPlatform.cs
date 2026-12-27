using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Notch;

/// <summary>Linux through X11, MPRIS and PulseAudio or PipeWire. On Wayland, Notch only sees the pointer above its own windows.</summary>
internal sealed unsafe class LinuxPlatform : UnixPlatform
{
    readonly DispatcherTimer _light = new() { Interval = TimeSpan.FromMilliseconds(400) };
    IntPtr _x;
    nuint _root,
        _window,
        _before;
    int _fixes = -1;
    bool _volumeKeys,
        _refused,
        _typing;
    readonly Dictionary<uint, Hotkey> _keys = [];

    public override Volume Volume { get; } = new LinuxVolume();
    public override MediaService Media { get; } = new LinuxMedia();

    // ---------- Window ----------

    public override void Attach(Window window)
    {
        _light.Tick += (_, _) =>
        {
            if (Backlight() is { } percent)
                OnBrightness(percent);
        };
        _light.Start();
        _x = X11.XOpenDisplay(IntPtr.Zero);
        if (_x == IntPtr.Zero)
            return;
        _root = X11.XDefaultRootWindow(_x);
        _window = (nuint)(window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero);
        if (X11.XFixesQueryExtension(_x, out _fixes, out _) != 0)
            X11.XFixesSelectSelectionInput(_x, _root, X11.XInternAtom(_x, "CLIPBOARD", 0), 1);
        else
            _fixes = -1;
        Grab(0x76, 4 | 8, Hotkey.Clipboard, true);
        X11.XFlush(_x);
    }

    public override void Detach()
    {
        _light.Stop();
        if (_x != IntPtr.Zero)
            X11.XCloseDisplay(_x);
        _x = IntPtr.Zero;
    }

    /// <summary>Below the desktop panel, if it is at the top.</summary>
    public override void Place(Window window)
    {
        if ((window.Screens.Primary ?? window.Screens.All.FirstOrDefault()) is not { } s)
            return;
        window.Position = new(s.Bounds.X + (int)Math.Round((s.Bounds.Width - window.Width * window.DesktopScaling) / 2), s.WorkingArea.Y);
    }

    public override (Point At, bool Down) Pointer(Window window)
    {
        if (_x == IntPtr.Zero || X11.XQueryPointer(_x, _root, out _, out _, out var x, out var y, out _, out _, out var mask) == 0)
            return (new(-1, -1), false);
        return (window.PointToClient(new(x, y)), (mask & 0x100) != 0);
    }

    public override void SetInputArea(Window window, Rect area)
    {
        if (_x == IntPtr.Zero)
            return;
        var px = PixelRect.FromRect(area, window.RenderScaling);
        var r = new X11.Rectangle
        {
            X = (short)px.X,
            Y = (short)px.Y,
            Width = (ushort)px.Width,
            Height = (ushort)px.Height,
        };
        X11.XShapeCombineRectangles(_x, _window, 2, 0, 0, &r, 1, 0, 0);
        X11.XFlush(_x);
    }

    public override bool FullscreenApp
    {
        get
        {
            if (
                _x == IntPtr.Zero
                || X11.Property(_x, _root, X11.XInternAtom(_x, "_NET_ACTIVE_WINDOW", 0)) is not [var active, ..]
                || active == 0
                || active == _window
            )
                return false;
            return X11.Property(_x, active, X11.XInternAtom(_x, "_NET_WM_STATE", 0))
                .Contains(X11.XInternAtom(_x, "_NET_WM_STATE_FULLSCREEN", 0));
        }
    }

    /// <summary>Windows of this type do not receive focus on their own.</summary>
    public override void SetTyping(Window window, bool on, bool giveBack)
    {
        if (_x == IntPtr.Zero)
        {
            base.SetTyping(window, on, giveBack);
            return;
        }
        if (on && !_typing)
            X11.XGetInputFocus(_x, out _before, out _);
        _typing = on;
        if (on)
        {
            window.Activate();
            X11.XSetInputFocus(_x, _window, 2, 0);
        }
        else if (giveBack && _before > 1 && _before != _window)
            X11.XSetInputFocus(_x, _before, 2, 0);
        X11.XFlush(_x);
    }

    // ---------- Keys ----------

    /// <summary>If the desktop already owns a key, X11 refuses and the desktop keeps it.</summary>
    void Grab(nuint symbol, uint modifiers, Hotkey key, bool on)
    {
        var code = X11.XKeysymToKeycode(_x, symbol);
        if (code == 0)
            return;
        if (on)
            _keys[code] = key;
        else
            _keys.Remove(code);
        // X11 treats Caps Lock and Num Lock as modifiers.
        foreach (var locks in new uint[] { 0, 2, 16, 18 })
            if (on)
                X11.XGrabKey(_x, code, modifiers | locks, _root, 0, 1, 1);
            else
                X11.XUngrabKey(_x, code, modifiers | locks, _root);
    }

    public override void GrabVolumeKeys(bool on)
    {
        if (_x == IntPtr.Zero || on == _volumeKeys)
            return;
        _volumeKeys = on;
        // On Wayland the grab seems to work, but the desktop still handles the keys.
        _refused = on && (Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 } || !X11.Try(_x, () => All(true)));
        // Either all keys or none: otherwise the two displays would take turns.
        if (!on || _refused)
            X11.Try(_x, () => All(false));

        void All(bool grab)
        {
            Grab(0x1008FF12, 0, Hotkey.Mute, grab);
            Grab(0x1008FF11, 0, Hotkey.VolumeDown, grab);
            Grab(0x1008FF13, 0, Hotkey.VolumeUp, grab);
        }
    }

    public override bool SystemShowsVolume => _refused || _x == IntPtr.Zero;

    void ReadEvents()
    {
        var e = stackalloc byte[192];
        while (X11.XPending(_x) > 0)
        {
            X11.XNextEvent(_x, e);
            var type = *(int*)e;
            if (type == 2 && _keys.TryGetValue(((X11.KeyEvent*)e)->KeyCode, out var key))
                OnHotkey(key);
            else if (_fixes >= 0 && type == _fixes)
                OnClipboard();
        }
    }

    public override void SendPaste()
    {
        if (_x == IntPtr.Zero)
            return;
        uint control = X11.XKeysymToKeycode(_x, 0xFFE3),
            v = X11.XKeysymToKeycode(_x, 0x76);
        foreach (var (code, press) in new[] { (control, 1), (v, 1), (v, 0), (control, 0) })
            X11.XTestFakeKeyEvent(_x, code, press, 0);
        X11.XFlush(_x);
    }

    public override IReadOnlyList<string> PrivateFormats => ["x-kde-passwordManagerHint"];

    // ---------- State ----------

    /// <summary>Read every 50 ms, so this call also collects the pending X11 events.</summary>
    public override bool CapsLock
    {
        get
        {
            if (_x == IntPtr.Zero)
                return false;
            ReadEvents();
            return X11.XkbGetIndicatorState(_x, 0x100, out var state) == 0 && (state & 1) != 0;
        }
    }

    static string Read(string path)
    {
        try
        {
            return File.ReadAllText(path).Trim();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    static double Number(string path) => double.TryParse(Read(path), out var n) ? n : 0;

    public override Power Power
    {
        get
        {
            const string root = "/sys/class/power_supply";
            if (!Directory.Exists(root))
                return default;
            foreach (var b in Directory.GetDirectories(root))
            {
                // Mice and headphones show up here too, marked "Device".
                if (Read($"{b}/type") != "Battery" || Read($"{b}/scope") == "Device")
                    continue;
                var plugged = Read($"{b}/status") != "Discharging";
                var (left, use) = (Number($"{b}/energy_now"), Number($"{b}/power_now"));
                if (left <= 0 || use <= 0)
                    (left, use) = (Number($"{b}/charge_now"), Number($"{b}/current_now"));
                return new(
                    true,
                    Math.Clamp(Number($"{b}/capacity") / 100, 0, 1),
                    plugged,
                    false,
                    !plugged && left > 0 && use > 0 ? TimeSpan.FromHours(Math.Min(left / use, 99)) : TimeSpan.Zero
                );
            }
            return default;
        }
    }

    static int? Backlight()
    {
        const string root = "/sys/class/backlight";
        if (!Directory.Exists(root) || Directory.GetDirectories(root).FirstOrDefault() is not { } b)
            return null;
        return Number($"{b}/max_brightness") is > 0 and var max ? (int)Math.Round(Number($"{b}/brightness") / max * 100) : null;
    }

    public override (ulong Idle, ulong Total) CpuTimes => ParseCpu(Read("/proc/stat"));
    public override ulong CpuTick => 10;
    public override double MemoryLoad => ParseMemory(Read("/proc/meminfo"));

    internal static (ulong Idle, ulong Total) ParseCpu(string stat)
    {
        // user nice system idle iowait irq softirq steal; guest is already part of user.
        var t = stat.Split('\n')[0]
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Skip(1)
            .Take(8)
            .Select(x => ulong.TryParse(x, out var n) ? n : 0)
            .ToArray();
        return t.Length < 5 ? default : (t[3] + t[4], t.Aggregate(0UL, (a, b) => a + b));
    }

    internal static double ParseMemory(string info)
    {
        double Of(string key) =>
            Regex.Match(info, $@"^{key}:\s+(\d+)", RegexOptions.Multiline) is { Success: true } m ? double.Parse(m.Groups[1].Value) : 0;
        return Of("MemTotal") is > 0 and var all ? Math.Clamp(1 - Of("MemAvailable") / all, 0, 1) : 0;
    }

    public override void Beep() => Tool.Start("canberra-gtk-play", ["-i", "complete"]);

    // ---------- Files and apps ----------

    static string[] DataFolders =>
        new[] { Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } h ? h : $"{Home}/.local/share" }
            .Concat(
                (Environment.GetEnvironmentVariable("XDG_DATA_DIRS") is { Length: > 0 } d ? d : "/usr/local/share:/usr/share").Split(':')
            )
            .Concat([$"{Home}/.local/share/flatpak/exports/share", "/var/lib/flatpak/exports/share", "/var/lib/snapd/desktop"])
            .Distinct()
            .ToArray();

    public override Task<List<AppEntry>> AppsAsync() =>
        Task.Run(() =>
        {
            var seen = new Dictionary<string, AppEntry?>();
            foreach (var folder in DataFolders.Select(d => Path.Combine(d, "applications")).Where(Directory.Exists))
            foreach (var f in Directory.EnumerateFiles(folder, "*.desktop", SearchOption.AllDirectories))
                // The user's own folder comes first and hides system entries of the same name.
                if (!seen.ContainsKey(Path.GetFileName(f)))
                    seen[Path.GetFileName(f)] =
                        ParseDesktop(Read(f), Lang.Code) is { } e && AppEntry.IsApp(f, e.Name) ? new(f, e.Name) : null;
            return seen.Values.OfType<AppEntry>().ToList();
        });

    /// <summary>Name and icon of an application menu entry, or null if it should not appear there.</summary>
    internal static (string Name, string Icon)? ParseDesktop(string text, string language)
    {
        var keys = new Dictionary<string, string>();
        foreach (var line in text.Split('\n').SkipWhile(l => l.Trim() != "[Desktop Entry]").Skip(1).TakeWhile(l => !l.StartsWith('[')))
            if (line.IndexOf('=') is > 0 and var i)
                keys.TryAdd(line[..i].Trim(), line[(i + 1)..].Trim());
        if (
            keys.GetValueOrDefault("Type") != "Application"
            || keys.GetValueOrDefault("NoDisplay") == "true"
            || keys.GetValueOrDefault("Hidden") == "true"
        )
            return null;
        var name = keys.GetValueOrDefault($"Name[{language}]") ?? keys.GetValueOrDefault("Name");
        return string.IsNullOrEmpty(name) ? null : (name, keys.GetValueOrDefault("Icon") ?? "");
    }

    /// <summary>Raster images only. If the icon exists only as SVG, the tile shows a neutral one.</summary>
    public override Bitmap? AppIcon(string id, int px)
    {
        if (ParseDesktop(Read(id), "") is not { Icon: { Length: > 0 } icon })
            return null;
        var files = icon.StartsWith('/')
            ? [icon]
            : DataFolders.SelectMany(d =>
                new[] { 128, 256, 96, 512, 64, 48 }
                    .Select(s => $"{d}/icons/hicolor/{s}x{s}/apps/{icon}.png")
                    .Append($"{d}/pixmaps/{icon}.png")
            );
        return files.FirstOrDefault(File.Exists) is { } file ? Thumbnail(file, px) : null;
    }

    public override void Launch(AppEntry app)
    {
        if (!Tool.Start("gio", ["launch", app.Id]))
            Tool.Start("gtk-launch", [Path.GetFileNameWithoutExtension(app.Id)]);
    }

    public override void Open(string path)
    {
        if (path == TaskManager)
            Tool.Start(path, []);
        else
            Tool.Start("xdg-open", [path]);
    }

    public override string? TaskManager =>
        new[] { "gnome-system-monitor", "plasma-systemmonitor", "resources", "missioncenter", "xfce4-taskmanager", "mate-system-monitor" }
            .Select(n => "/usr/bin/" + n)
            .FirstOrDefault(File.Exists);

    public override void OpenTerminal(string folder, string cli, IReadOnlyList<string> arguments)
    {
        var command = arguments.Prepend(cli).ToArray();
        foreach (
            var (name, before) in new (string, string[])[]
            {
                ("gnome-terminal", ["--"]),
                ("ptyxis", ["--"]),
                ("konsole", ["-e"]),
                ("kitty", []),
                ("alacritty", ["-e"]),
                ("xfce4-terminal", ["-x"]),
                ("x-terminal-emulator", ["-e"]),
                ("xterm", ["-e"]),
            }
        )
            if (File.Exists("/usr/bin/" + name) && Tool.Start("/usr/bin/" + name, [.. before, .. command], folder))
                return;
    }

    static string Entry =>
        Path.Combine(
            Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } c ? c : $"{Home}/.config",
            "autostart",
            "notch.desktop"
        );

    /// <summary>Only true if the entry points to exactly this file.</summary>
    public override bool Autostart
    {
        get => File.Exists(Entry) && File.ReadAllText(Entry).Contains($"Exec=\"{Environment.ProcessPath}\"");
        set
        {
            if (!value)
            {
                File.Delete(Entry);
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Entry)!);
            File.WriteAllText(Entry, $"[Desktop Entry]\nType=Application\nName=Notch\nExec=\"{Environment.ProcessPath}\"\n");
        }
    }

    public override string? UpdatePackage => RuntimeInformation.ProcessArchitecture == Architecture.X64 ? "Notch-linux-x64.tar.gz" : null;

    public override void InstallUpdate(string package, string[] arguments)
    {
        var files = package + "-files";
        Directory.CreateDirectory(files);
        using (var zipped = File.OpenRead(package))
        using (var tar = new GZipStream(zipped, CompressionMode.Decompress))
            TarFile.ExtractToDirectory(tar, files, false);
        Updates.Replace(Path.Combine(files, "Notch"), AppContext.BaseDirectory);
        if (!Tool.Start(Environment.ProcessPath!, arguments))
            throw new IOException("The new version did not start");
    }
}
