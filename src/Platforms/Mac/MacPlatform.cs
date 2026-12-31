using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Notch;

/// <summary>
/// macOS. In full screen the system hides Notch by itself, because it only appears on regular desktops.
/// The volume keys need permission under Accessibility. There is no official way to read the brightness.
/// </summary>
internal sealed class MacPlatform : UnixPlatform
{
    readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(500) };
    IntPtr _window,
        _before;
    nint _copies;
    Rect _area;
    bool _through,
        _volumeKeys,
        _caught,
        _asked;

    public override Volume Volume { get; } = new MacVolume();
    public override MediaService Media { get; } = new MacMedia();

    // ---------- Window ----------

    public override void Attach(Window window)
    {
        _window = (window.TryGetPlatformHandle() as IMacOSTopLevelPlatformHandle)?.NSWindow ?? IntPtr.Zero;
        if (_window == IntPtr.Zero)
            return;
        // On every desktop, but not in Mission Control or the window switcher.
        Mac.Send(_window, "setCollectionBehavior:", 1 | 16 | 64);
        Mac.Set(_window, "setHasShadow:", false);
        KeepOnTop();
        if (!Mac.OnClipboardKey(() => OnHotkey(Hotkey.Clipboard)))
            Log.Write("The shortcut ⌃⌥V is already taken", new InvalidOperationException());
        _copies = Copies;
        _watch.Tick += (_, _) => Watch();
        _watch.Start();
    }

    public override void Detach()
    {
        GrabVolumeKeys(false);
        _watch.Stop();
    }

    void Watch()
    {
        // The permission may arrive at any time while Notch is running.
        if (_volumeKeys && !_caught)
            CatchVolumeKeys();
        Mac.Pool(() =>
        {
            var front = Mac.Send(Mac.Send(Mac.Class("NSWorkspace"), "sharedWorkspace"), "frontmostApplication");
            if (front != IntPtr.Zero && (int)Mac.Send(front, "processIdentifier") != Environment.ProcessId && front != _before)
            {
                if (_before != IntPtr.Zero)
                    Mac.Send(_before, "release");
                _before = Mac.Send(front, "retain");
            }
            return 0;
        });
        if (Copies is var now && now != _copies)
        {
            _copies = now;
            OnClipboard();
        }
    }

    static nint Copies => Mac.Pool(() => Mac.Send(Mac.Send(Mac.Class("NSPasteboard"), "generalPasteboard"), "changeCount"));

    public override void Place(Window window)
    {
        if (_window == IntPtr.Zero)
            return;
        // Cocoa counts from the bottom left, so the top edge of the main display is at its height.
        var screen = Mac.MainDisplay;
        Mac.Set(_window, "setFrameTopLeftPoint:", new Mac.CGPoint { X = Left(window), Y = screen.Height });
    }

    static double Left(Window window) => Math.Round((Mac.MainDisplay.Width - window.Width) / 2);

    /// <summary>Above the menu bar.</summary>
    public override void KeepOnTop()
    {
        if (_window != IntPtr.Zero && Mac.Send(_window, "level") != 26)
            Mac.Send(_window, "setLevel:", 26);
    }

    public override void SetInputArea(Window window, Rect area) => _area = area;

    public override (Point At, bool Down) Pointer(Window window)
    {
        var (m, down) = (Mac.Mouse, Mac.ButtonDown);
        var at = new Point(m.X - Left(window), m.Y);
        // Here a window accepts clicks either everywhere or nowhere, so the pointer position decides.
        var through = !_area.Contains(at);
        if (_window != IntPtr.Zero && through != _through && !(down && through))
        {
            _through = through;
            Mac.Set(_window, "setIgnoresMouseEvents:", through);
        }
        return (at, down);
    }

    public override void SetTyping(Window window, bool on, bool giveBack)
    {
        if (on)
            window.Activate();
        else if (giveBack)
            Return();
    }

    void Return()
    {
        if (_before != IntPtr.Zero)
            Mac.Send(_before, "activateWithOptions:", 2);
    }

    public override Size Cutout
    {
        get
        {
            // Only Macs with Apple silicon have a camera in the display.
            if (System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture != System.Runtime.InteropServices.Architecture.Arm64)
                return default;
            return Mac.Pool(() =>
            {
                var screen = Mac.Send(Mac.Send(Mac.Class("NSScreen"), "screens"), "firstObject");
                if (screen == IntPtr.Zero || !Mac.Knows(screen, "auxiliaryTopLeftArea"))
                    return default;
                var (insets, left, right) = (
                    Mac.Rect(screen, "safeAreaInsets"),
                    Mac.Rect(screen, "auxiliaryTopLeftArea"),
                    Mac.Rect(screen, "auxiliaryTopRightArea")
                );
                return insets.X <= 0 || right.Width <= 0 ? default : new Size(right.X - left.X - left.Width, insets.X); // The first value is "top".
            });
        }
    }

    public override bool Animations =>
        !Mac.Is(Mac.Send(Mac.Class("NSWorkspace"), "sharedWorkspace"), "accessibilityDisplayShouldReduceMotion");

    // ---------- Keys and state ----------

    public override void GrabVolumeKeys(bool on)
    {
        if (on == _volumeKeys)
            return;
        _volumeKeys = on;
        if (on && !_caught)
            CatchVolumeKeys();
        else
            Mac.EnableVolumeKeys(on);
    }

    void CatchVolumeKeys()
    {
        var ask = !_asked;
        _asked = true;
        if (!Mac.MayCatchKeys(ask))
            return;
        _caught = Mac.CatchVolumeKeys(key =>
        {
            // Covered by an app in full screen, Notch could not show anything, so macOS does.
            if (!Visible)
                return false;
            if (key is { } pressed)
                OnHotkey(pressed);
            return true;
        });
    }

    /// <summary>The second bit of the occlusion state means that at least a part of the window can be seen.</summary>
    bool Visible => (Mac.Send(_window, "occlusionState") & 2) != 0;

    /// <summary>In full screen, or while the display sleeps or is locked.</summary>
    public override bool Covered => _window != IntPtr.Zero && !Visible;

    public override string ClipboardKeys => "⌃⌥V";
    public override IReadOnlyList<string> PrivateFormats => ["org.nspasteboard.ConcealedType", "org.nspasteboard.TransientType"];

    public override async void SendPaste()
    {
        Return();
        await Task.Delay(150);
        Mac.Paste();
    }

    public override bool CapsLock => Mac.CapsLock;
    public override Power Power => Mac.Pool(Mac.Power);
    public override (ulong Idle, ulong Total) CpuTimes => Mac.CpuTimes();
    public override ulong CpuTick => 10;
    public override double MemoryLoad => Mac.MemoryLoad();

    public override void Beep() => Mac.NSBeep();

    // ---------- Files and apps ----------

    public override Bitmap? Thumbnail(string path, int px) => base.Thumbnail(path, px) ?? AppIcon(path, px);

    /// <summary>The icon from Finder.</summary>
    public override Bitmap? AppIcon(string id, int px) =>
        Mac.Pool(() =>
        {
            var path = Mac.Text(id);
            try
            {
                var image = Mac.Send(Mac.Send(Mac.Class("NSWorkspace"), "sharedWorkspace"), "iconForFile:", path);
                // Render only the size we need. Rendering every size up to 1024 points takes noticeably long per app.
                var picture = image == IntPtr.Zero ? IntPtr.Zero : Mac.Drawn(image, px);
                if (picture == IntPtr.Zero)
                    return null;
                var rep = Mac.Send(Mac.Send(Mac.Send(Mac.Class("NSBitmapImageRep"), "alloc"), "initWithCGImage:", picture), "autorelease");
                var png = Mac.Send(rep, "representationUsingType:properties:", 4, Mac.Send(Mac.Class("NSDictionary"), "dictionary"));
                if (png == IntPtr.Zero)
                    return null;
                var data = new byte[(int)Mac.Send(png, "length")];
                System.Runtime.InteropServices.Marshal.Copy(Mac.Send(png, "bytes"), data, 0, data.Length);
                return Bitmap.DecodeToWidth(new MemoryStream(data), px);
            }
            finally
            {
                Mac.CFRelease(path);
            }
        });

    public override Task<List<AppEntry>> AppsAsync() =>
        Task.Run(() =>
        {
            var list = new List<AppEntry>();
            foreach (var root in new[] { "/Applications", "/System/Applications", $"{Home}/Applications" })
                Collect(root, 2);
            return list;

            void Collect(string folder, int deep)
            {
                try
                {
                    foreach (var d in Directory.EnumerateDirectories(folder))
                        if (!d.EndsWith(".app"))
                        {
                            if (deep > 1)
                                Collect(d, deep - 1);
                        }
                        else if (Path.GetFileNameWithoutExtension(d) is var name && AppEntry.IsApp(d, name))
                            list.Add(new(d, name));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        });

    public override void Launch(AppEntry app) => Open(app.Id);

    public override void Open(string path) => Tool.Start("/usr/bin/open", [path]);

    public override string? PowerSettings => "x-apple.systempreferences:com.apple.preference.battery";
    public override string? TaskManager => "/System/Applications/Utilities/Activity Monitor.app";

    /// <summary>A .command file opens in Terminal without Notch needing permission to control it.</summary>
    public override void OpenTerminal(string folder, string cli, IReadOnlyList<string> arguments)
    {
        var file = Path.Combine(Path.GetTempPath(), $"notch-{Guid.NewGuid():N}.command");
        File.WriteAllText(
            file,
            $"#!/bin/sh\nrm -f \"$0\"\ncd {Quote(folder)}\nexec {string.Join(' ', arguments.Prepend(cli).Select(Quote))}\n"
        );
#pragma warning disable CA1416 // Only runs on macOS.
        File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
#pragma warning restore CA1416
        Open(file);
    }

    static string Agent => $"{Home}/Library/LaunchAgents/notch.autostart.plist";
    static string Entry => $"<string>{SecurityElement.Escape(Environment.ProcessPath)}</string>";

    /// <summary>Only true if the entry points to exactly this file.</summary>
    public override bool Autostart
    {
        get => File.Exists(Agent) && File.ReadAllText(Agent).Contains(Entry);
        set
        {
            if (!value)
            {
                File.Delete(Agent);
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Agent)!);
            File.WriteAllText(
                Agent,
                $"""
                <?xml version="1.0" encoding="UTF-8"?>
                <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
                <plist version="1.0"><dict>
                  <key>Label</key><string>notch.autostart</string>
                  <key>ProgramArguments</key><array>{Entry}</array>
                  <key>RunAtLoad</key><true/>
                </dict></plist>
                """
            );
        }
    }

    static string? Bundle =>
        Environment.ProcessPath is { } path && path.EndsWith(".app/Contents/MacOS/Notch", StringComparison.Ordinal)
            ? path[..^"/Contents/MacOS/Notch".Length]
            : null;

    public override string? InstallLocation => Bundle == null ? null : Path.Combine(Home, "Applications", "Notch.app");
    public override bool IsInstalled =>
        Bundle is { } app
        && (
            app.StartsWith("/Applications/", StringComparison.Ordinal) || app.StartsWith($"{Home}/Applications/", StringComparison.Ordinal)
        );

    public override void InstallCopy(string[] arguments) => Deploy(Bundle!, InstallLocation!, false, app => LaunchCopy(app, arguments));

    // A translocated copy runs from a read-only mount. Install it first.
    public override string? UpdatePackage =>
        Bundle == null || Bundle.Contains("/AppTranslocation/") ? null
        : RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "Notch-macos-arm64.zip"
        : "Notch-macos-x64.zip";

    public override void InstallUpdate(string package, string[] arguments) =>
        Deploy(Unpack(package), Bundle!, true, app => LaunchCopy(app, arguments));

    internal static string Unpack(string package)
    {
        var files = package + "-files";
        Run("/usr/bin/ditto", "-x", "-k", package, files);
        return Path.Combine(files, "Notch.app");
    }

    static void LaunchCopy(string app, string[] arguments) => Run("/usr/bin/open", ["-n", app, "--args", .. arguments]);

    internal static void Deploy(string source, string destination, bool replace, Action<string> launch)
    {
        var parent = Path.GetDirectoryName(destination)!;
        Directory.CreateDirectory(parent);
        // Stage on the destination volume. Keep the old bundle until the replacement launches.
        var stage = Path.Combine(parent, $".notch-{Guid.NewGuid():N}");
        var next = Path.Combine(stage, "Notch.app");
        var old = Path.Combine(stage, "Previous.app");
        Directory.CreateDirectory(stage);
        try
        {
            Run("/usr/bin/ditto", source, next);
            Run("/usr/bin/codesign", "--verify", "--deep", "--strict", next);
            if (!File.Exists(Path.Combine(next, "Contents", "MacOS", "Notch")))
                throw new InvalidDataException("Missing Notch executable");
            if (replace)
                Directory.Move(destination, old);
            try
            {
                Directory.Move(next, destination);
                try
                {
                    launch(destination);
                }
                catch
                {
                    Directory.Move(destination, next);
                    throw;
                }
            }
            catch
            {
                if (replace)
                    Directory.Move(old, destination);
                throw;
            }
            Updates.Discard(old);
        }
        finally
        {
            // Keep the backup if restoring it failed.
            if (!Directory.Exists(old))
                Updates.Discard(stage);
        }
    }

    static void Run(string file, params string[] arguments)
    {
        using var p = Process.Start(file, arguments);
        p.WaitForExit();
        if (p.ExitCode != 0)
            throw new IOException($"{Path.GetFileName(file)} ended with {p.ExitCode}");
    }
}
