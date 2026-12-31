using System.Diagnostics;
using System.IO.Compression;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Microsoft.Win32;

namespace Notch;

internal sealed class WindowsPlatform : Platform
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    readonly AudioMeter _meter = new();
    readonly VolumeKeys _keys;
    IntPtr _hwnd,
        _brightness,
        _before;
    bool _typing,
        _volumeKeys;
    PixelRect _area;

    public override Volume Volume { get; } = new WindowsVolume();
    public override MediaService Media { get; } = new WindowsMedia();

    public WindowsPlatform() => _keys = new(OnHotkey);

    // ---------- Window ----------

    public override void Prepare(Window window)
    {
        // The window never takes the focus and does not appear in Alt+Tab. Avalonia queries the style again on every change.
        Win32Properties.AddWindowStylesCallback(
            window,
            (style, ex) => (style, (_typing ? ex & ~Native.NOACTIVATE : ex | Native.NOACTIVATE) | Native.TOOLWINDOW)
        );
        Win32Properties.AddWndProcHookCallback(window, Hook);
    }

    public override void Attach(Window window)
    {
        _hwnd = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        Native.AllowFocus(_hwnd, false);
        Native.RemoveBorder(_hwnd);
        Native.AddClipboardFormatListener(_hwnd);
        if (!Native.RegisterHotKey(_hwnd, 1 + (int)Hotkey.Clipboard, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, 0x56))
            Log.Write("The shortcut Ctrl+Alt+V is already taken", new InvalidOperationException());
        _brightness = Native.WatchBrightness(_hwnd);
    }

    public override void Detach()
    {
        if (_hwnd == IntPtr.Zero)
            return;
        GrabVolumeKeys(false);
        Native.RemoveClipboardFormatListener(_hwnd);
        Native.UnregisterHotKey(_hwnd, 1 + (int)Hotkey.Clipboard);
        if (_brightness != IntPtr.Zero)
            Native.UnregisterPowerSettingNotification(_brightness);
        _hwnd = IntPtr.Zero;
    }

    IntPtr Hook(IntPtr h, uint msg, IntPtr wp, IntPtr lp, ref bool handled)
    {
        switch (msg)
        {
            case Native.WM_MOUSEACTIVATE when !_typing:
                handled = true;
                return Native.MA_NOACTIVATE;
            case Native.WM_CLIPBOARDUPDATE:
                OnClipboard();
                break;
            case Native.WM_POWERBROADCAST when wp.ToInt64() == Native.PBT_POWERSETTINGCHANGE && Native.BrightnessOf(lp) is { } percent:
                OnBrightness(percent);
                break;
            case Native.WM_HOTKEY when wp.ToInt64() is >= 1 and <= 4 and var id:
                OnHotkey((Hotkey)(id - 1));
                handled = true;
                break;
        }
        return IntPtr.Zero;
    }

    public override void Place(Window window)
    {
        if (window.Screens.Primary is not { } screen)
            return;
        window.Position = new(
            screen.Bounds.X + (int)Math.Round((screen.Bounds.Width - window.Width * screen.Scaling) / 2),
            screen.Bounds.Y
        );
        _area = default;
    }

    public override (Point At, bool Down) Pointer(Window window)
    {
        Native.GetCursorPos(out var p);
        return (window.PointToClient(new(p.X, p.Y)), Native.LeftButtonDown);
    }

    public override void SetInputArea(Window window, Rect area)
    {
        if (_hwnd == IntPtr.Zero)
            return;
        var px = PixelRect.FromRect(area, window.RenderScaling);
        if (px == _area)
            return;
        _area = px;
        Native.SetRegion(_hwnd, px.X, px.Y, px.Right, px.Bottom);
    }

    public override void KeepOnTop() => Native.KeepOnTop(_hwnd);

    public override bool MovingWindow => Native.IsMovingWindow();
    public override bool FullscreenApp => Native.IsFullscreenAppActive(_hwnd);
    public override bool Animations => Native.Animations;

    public override void SetTyping(Window window, bool on, bool giveBack)
    {
        if (_hwnd == IntPtr.Zero)
            return;
        if (on != _typing)
        {
            _typing = on;
            if (on)
                _before = Native.GetForegroundWindow();
            else if (giveBack && Native.GetForegroundWindow() == _hwnd && _before != _hwnd)
                Native.SetForegroundWindow(_before);
            Native.AllowFocus(_hwnd, on);
        }
        if (on)
            window.Activate();
    }

    // ---------- Keys ----------

    /// <summary>
    /// The hook catches the keys first. While an app with administrator rights is in front, Windows skips the hook,
    /// and the registered hotkeys take over.
    /// </summary>
    public override void GrabVolumeKeys(bool on)
    {
        if (_hwnd == IntPtr.Zero || on == _volumeKeys)
            return;
        _volumeKeys = on;
        if (on)
            _keys.Start();
        else
            _keys.Stop();
        foreach (
            var (id, key, mod) in new[]
            {
                (Hotkey.Mute, 0xADu, Native.MOD_NOREPEAT),
                (Hotkey.VolumeDown, 0xAEu, 0u),
                (Hotkey.VolumeUp, 0xAFu, 0u),
            }
        )
            if (!on)
                Native.UnregisterHotKey(_hwnd, 1 + (int)id);
            else if (!Native.RegisterHotKey(_hwnd, 1 + (int)id, mod, key))
                Log.Write("A volume key is already taken", new InvalidOperationException());
    }

    public override void SendPaste() => Native.SendPaste();

    public override IReadOnlyList<string> PrivateFormats => ["ExcludeClipboardContentFromMonitorProcessing", "Clipboard Viewer Ignore"];

    // ---------- State ----------

    public override bool CapsLock => Native.CapsLock;
    public override Power Power => Native.PowerStatus();
    public override (ulong Idle, ulong Total) CpuTimes => Native.CpuTimes();
    public override ulong CpuTick => 1_000_000; // 0.1 s
    public override double MemoryLoad => Native.MemoryLoad();

    public override double Peak() => _meter.Peak();

    // ---------- Files and apps ----------

    public override Bitmap? Thumbnail(string path, int px) => Native.Thumbnail(path, px);

    public override Bitmap? AppIcon(string id, int px) => Native.Thumbnail("shell:AppsFolder\\" + id, px);

    /// <summary>Everything the Start menu shows, including Store apps.</summary>
    public override Task<List<AppEntry>> AppsAsync()
    {
        var done = new TaskCompletionSource<List<AppEntry>>();
        // The shell requires an STA thread.
        var t = new Thread(() =>
        {
            var list = new List<AppEntry>();
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
                foreach (var item in shell.NameSpace("shell:AppsFolder").Items())
                {
                    string id = item.Path,
                        name = item.Name;
                    if (AppEntry.IsApp(id, name))
                        list.Add(new(id, name));
                }
            }
            catch (Exception e)
            {
                Log.Write("Listing apps", e);
            }
            done.SetResult(list);
        })
        {
            IsBackground = true,
        };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        return done.Task;
    }

    public override void Launch(AppEntry app)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { "shell:AppsFolder\\" + app.Id } });
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            Log.Write("Launching an app", e);
        }
    }

    public override void Open(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            Log.Write(path, e);
        }
    }

    public override string? PowerSettings => "ms-settings:powersleep";
    public override string? TaskManager => "taskmgr.exe";

    public override void Beep() => Native.MessageBeep(0x30);

    // ---------- CLIs ----------

    public override string[] CliNames(string name) => [name + ".exe", name + ".cmd"];

    public override IEnumerable<string> CliFolders =>
        [Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm")];

    public override void OpenTerminal(string folder, string cli, IReadOnlyList<string> arguments)
    {
        try
        {
            var wt = new ProcessStartInfo("wt.exe") { UseShellExecute = true };
            foreach (var a in new[] { "-d", folder, cli }.Concat(arguments))
                wt.ArgumentList.Add(a);
            Process.Start(wt);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // No Windows Terminal: use a console window directly.
            var direct = new ProcessStartInfo(cli) { UseShellExecute = true, WorkingDirectory = folder };
            foreach (var a in arguments)
                direct.ArgumentList.Add(a);
            Process.Start(direct);
        }
    }

    /// <summary>Only true if the entry points to exactly this file.</summary>
    public override bool Autostart
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue("Notch") is string s && s.Trim('"').Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value)
                key.SetValue("Notch", $"\"{Environment.ProcessPath}\"");
            else
                key.DeleteValue("Notch", false);
        }
    }

    // The release is a self-contained single file. Never copy a development host or dotnet.exe.
    public override string? InstallLocation =>
        string.Equals(Path.GetFileName(Environment.ProcessPath), "Notch.exe", StringComparison.OrdinalIgnoreCase)
        && !File.Exists(Path.Combine(AppContext.BaseDirectory, "Notch.dll"))
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Notch")
            : null;

    public override bool IsInstalled =>
        InstallLocation != null
        && string.Equals(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), InstallLocation, StringComparison.OrdinalIgnoreCase);

    public override void InstallCopy(string[] arguments)
    {
        var programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs, Environment.SpecialFolderOption.Create);
        Deploy(
            InstallLocation!,
            programs,
            exe =>
            {
                var info = new ProcessStartInfo(exe) { WorkingDirectory = InstallLocation! };
                foreach (var arg in arguments)
                    info.ArgumentList.Add(arg);
                Process.Start(info)!.Dispose();
            }
        );
    }

    internal static void Deploy(string destination, string programs, Action<string> launch)
    {
        var shortcut = Path.Combine(programs, "Notch.lnk");
        var exe = Path.Combine(destination, "Notch.exe");
        var stage = destination + "-" + Guid.NewGuid().ToString("N");
        var link = Path.Combine(programs, $"Notch-{Guid.NewGuid():N}.lnk");
        Directory.CreateDirectory(stage);
        try
        {
            File.Copy(Environment.ProcessPath!, Path.Combine(stage, "Notch.exe"));
            foreach (var name in new[] { "LICENSE", "THIRD_PARTY_LICENSES.md" })
                if (File.Exists(Path.Combine(AppContext.BaseDirectory, name)))
                    File.Copy(Path.Combine(AppContext.BaseDirectory, name), Path.Combine(stage, name));
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            dynamic entry = shell.CreateShortcut(link);
            entry.TargetPath = exe;
            entry.WorkingDirectory = destination;
            entry.Save();
            Directory.Move(stage, destination);
            try
            {
                File.Move(link, shortcut);
                try
                {
                    launch(exe);
                }
                catch
                {
                    File.Delete(shortcut);
                    throw;
                }
            }
            catch
            {
                Directory.Move(destination, stage);
                throw;
            }
        }
        finally
        {
            Updates.Discard(link);
            Updates.Discard(stage);
        }
    }

    public override string? UpdatePackage => InstallLocation == null ? null : "Notch-windows-x64.zip";

    public override void InstallUpdate(string package, string[] arguments)
    {
        var files = package + "-files";
        ZipFile.ExtractToDirectory(package, files);
        var source = Path.Combine(files, "Notch");
        if (!File.Exists(Path.Combine(source, "Notch.exe")))
            throw new InvalidDataException("Missing Notch.exe");
        Updates.Replace(source, AppContext.BaseDirectory, () => Process.Start(Environment.ProcessPath!, arguments).Dispose());
    }
}
