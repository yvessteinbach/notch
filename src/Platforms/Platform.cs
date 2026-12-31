using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;

namespace Notch;

/// <summary>State of the power supply. Without a battery, <see cref="Battery"/> is false.</summary>
internal readonly record struct Power(bool Battery, double Level, bool Plugged, bool Saver, TimeSpan Left);

internal enum Hotkey
{
    Clipboard,
    Mute,
    VolumeDown,
    VolumeUp,
}

/// <summary>
/// Everything that comes from the operating system, in one place. What a system cannot do keeps the default from here,
/// so the feature is simply missing instead of getting in the way.
/// </summary>
internal abstract class Platform
{
    public static Platform Current { get; } = Create();

    static Platform Create()
    {
#if WINDOWS_APP
        return new WindowsPlatform();
#else
        return OperatingSystem.IsMacOS() ? new MacPlatform()
            : OperatingSystem.IsLinux() ? new LinuxPlatform()
            : new BarePlatform();
#endif
    }

    // ---------- Window ----------

    /// <summary>Before the window is first shown.</summary>
    public virtual void Prepare(Window window) { }

    /// <summary>After the window is first shown, once it exists in the system.</summary>
    public virtual void Attach(Window window) { }

    public virtual void Detach() { }

    public abstract void Place(Window window);

    /// <summary>Pointer in window coordinates and whether the left button is down.</summary>
    public abstract (Point At, bool Down) Pointer(Window window);

    /// <summary>Only this part of the window accepts clicks, the rest lets them through.</summary>
    public virtual void SetInputArea(Window window, Rect area) { }

    public virtual void KeepOnTop() { }

    /// <summary>Is a window being moved, rather than a file being dragged?</summary>
    public virtual bool MovingWindow => false;
    public virtual bool FullscreenApp => false;

    /// <summary>The window is there, but nobody can see it right now, so messages should wait.</summary>
    public virtual bool Covered => false;

    /// <summary>Notch may take the focus for typing. Afterwards it returns to the previous app, unless <paramref name="giveBack"/> is false.</summary>
    public virtual void SetTyping(Window window, bool on, bool giveBack)
    {
        if (on)
            window.Activate();
    }

    /// <summary>Camera cutout at the top of the main display, otherwise empty.</summary>
    public virtual Size Cutout => default;
    public virtual bool Animations => true;

    // ---------- Events ----------

    public event Action? ClipboardChanged;
    public event Action<int>? BrightnessChanged;
    public event Action<Hotkey>? HotkeyPressed;

    protected void OnClipboard() => ClipboardChanged?.Invoke();

    protected void OnBrightness(int percent) => BrightnessChanged?.Invoke(percent);

    protected void OnHotkey(Hotkey key) => HotkeyPressed?.Invoke(key);

    /// <summary>What the clipboard shortcut is called on this system.</summary>
    public virtual string ClipboardKeys => T("Ctrl+Alt+V");

    /// <summary>Takes over the volume keys so the system does not show its own display as well.</summary>
    public virtual void GrabVolumeKeys(bool on) { }

    /// <summary>True if the system insists on its own volume display. Notch then stays quiet, so that there are never two.</summary>
    public virtual bool SystemShowsVolume => false;

    public virtual void SendPaste() { }

    /// <summary>Password managers use these to mark content nobody should record.</summary>
    public virtual IReadOnlyList<string> PrivateFormats => [];

    // ---------- State ----------

    public abstract Volume Volume { get; }
    public abstract MediaService Media { get; }
    public virtual bool CapsLock => false;
    public virtual Power Power => default;

    /// <summary>Idle and total time of all cores, in any unit.</summary>
    public virtual (ulong Idle, ulong Total) CpuTimes => default;

    /// <summary>This much CPU time has to pass between two readings, otherwise they are too inaccurate.</summary>
    public virtual ulong CpuTick => 1;
    public virtual double MemoryLoad => 0;

    double _phase;

    /// <summary>Output level. Where it cannot be measured, a calm movement.</summary>
    public virtual double Peak()
    {
        _phase += 0.21;
        return 0.6 + 0.25 * Math.Sin(_phase) + 0.15 * Math.Sin(_phase * 2.7);
    }

    // ---------- Files and apps ----------

    /// <summary>Thumbnail or icon of a file. Runs in the background.</summary>
    public abstract Bitmap? Thumbnail(string path, int px);
    public abstract Task<List<AppEntry>> AppsAsync();

    /// <summary>Runs in the background.</summary>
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

    // ---------- Installation and updates ----------

    /// <summary>Only standalone distributions can install a copy of themselves.</summary>
    public virtual string? InstallLocation => null;
    public virtual bool IsInstalled => false;

    public virtual void InstallCopy(string[] arguments) => throw new PlatformNotSupportedException();

    /// <summary>File of a release that belongs to this system. Null if this copy cannot replace itself.</summary>
    public virtual string? UpdatePackage => null;

    /// <summary>Replaces this copy with the downloaded one and starts it. Whatever fails throws. Runs in the background.</summary>
    public virtual void InstallUpdate(string package, string[] arguments) => throw new PlatformNotSupportedException();
}
