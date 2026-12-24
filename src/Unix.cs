using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Notch;

/// <summary>Was Mac und Linux gemeinsam haben.</summary>
internal abstract class UnixPlatform : Platform
{
    protected static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    static readonly string[] Pictures = [".png", ".jpg", ".jpeg", ".webp", ".gif", ".bmp"];

    public override Bitmap? Thumbnail(string path, int px)
    {
        if (!Pictures.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)) return null;
        try { using var f = File.OpenRead(path); return Bitmap.DecodeToWidth(f, px); }
        catch (Exception e) { Log.Write("Vorschaubild", e); return null; }
    }

    /// <summary>Als App gestartet fehlt der PATH aus der Shell, darum die üblichen Orte von Homebrew, npm und nvm.</summary>
    public override IEnumerable<string> CliFolders
    {
        get
        {
            foreach (var d in new[] { "/opt/homebrew/bin", "/usr/local/bin", "/usr/bin", $"{Home}/.claude/local", $"{Home}/.npm-global/bin", $"{Home}/.bun/bin", $"{Home}/.volta/bin" }) yield return d;
            var nvm = $"{Home}/.nvm/versions/node";
            if (Directory.Exists(nvm)) foreach (var d in Directory.GetDirectories(nvm).OrderDescending()) yield return Path.Combine(d, "bin");
        }
    }

    protected static string Quote(string s) => "'" + s.Replace("'", "'\\''") + "'";
}

/// <summary>Kleine Hilfen für die Programme, die beide Systeme mitbringen.</summary>
internal static class Tool
{
    static readonly List<Process> Following = [];

    static Tool() => AppDomain.CurrentDomain.ProcessExit += (_, _) => { lock (Following) foreach (var p in Following) try { p.Kill(); } catch (InvalidOperationException) { } };

    static ProcessStartInfo Info(string file, string[] args)
    {
        var i = new ProcessStartInfo(file) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) i.ArgumentList.Add(a);
        i.Environment["LC_ALL"] = "C.UTF-8";
        return i;
    }

    /// <summary>Startet ein Programm und wartet nicht darauf.</summary>
    public static bool Start(string file, string[] args, string? folder = null)
    {
        try
        {
            var i = new ProcessStartInfo(file) { UseShellExecute = false };
            foreach (var a in args) i.ArgumentList.Add(a);
            if (folder != null) i.WorkingDirectory = folder;
            return Process.Start(i) != null;
        }
        catch (System.ComponentModel.Win32Exception e) { Log.Write(file, e); return false; }
    }

    /// <summary>Ausgabe eines kurzen Befehls, leer bei einem Fehler. Nicht im Takt der Oberfläche aufrufen.</summary>
    public static async Task<string> Output(string file, params string[] args)
    {
        try
        {
            using var p = Process.Start(Info(file, args))!;
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            _ = p.StandardError.ReadToEndAsync();
            try { var text = await p.StandardOutput.ReadToEndAsync(stop.Token); await p.WaitForExitAsync(stop.Token); return p.ExitCode == 0 ? text : ""; }
            catch (OperationCanceledException) { p.Kill(); return ""; }
        }
        catch (Exception e) { Log.Write(file, e); return ""; }
    }

    /// <summary>Lässt ein Programm mitlaufen und meldet jede Zeile auf dem Thread der Oberfläche. Endet es, folgt nach einer Pause ein neuer Versuch.</summary>
    public static async void Follow(string file, string[] args, Action<string> line)
    {
        for (var tries = 0; tries < 5; tries++)
        {
            try
            {
                using var p = Process.Start(Info(file, args))!;
                lock (Following) Following.Add(p);
                _ = p.StandardError.ReadToEndAsync();
                while (await p.StandardOutput.ReadLineAsync() is { } text) if (text != "") Dispatcher.UIThread.Post(() => line(text));
                lock (Following) Following.Remove(p);
            }
            catch (Exception e) { Log.Write(file, e); return; }
            await Task.Delay(5000);
        }
    }

    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };

    /// <summary>Cover von einer Datei oder einer Adresse, die der Player nennt.</summary>
    public static async Task<Stream?> Picture(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var u)) return null;
        try { return u.IsFile ? new MemoryStream(await File.ReadAllBytesAsync(u.LocalPath)) : u.Scheme == "https" ? new MemoryStream(await Http.GetByteArrayAsync(u)) : null; }
        catch (Exception e) { Log.Write("Cover laden", e); return null; }
    }
}

/// <summary>Kein bekanntes System: nur die Oberfläche. Damit lässt sich die Ausgabe für Mac und Linux auch unter Windows prüfen.</summary>
internal sealed class BarePlatform : UnixPlatform
{
    public override Volume Volume { get; } = new NoVolume();
    public override MediaService Media { get; } = new NoMedia();
    public override void Place(Window window) { }
    public override (Point At, bool Down) Pointer(Window window) => (new(-1, -1), false);
    public override Task<List<AppEntry>> AppsAsync() => Task.FromResult(new List<AppEntry>());
    public override Bitmap? AppIcon(string id, int px) => null;
    public override void Launch(AppEntry app) { }
    public override void Open(string path) { }
    public override void OpenTerminal(string folder, string cli, IReadOnlyList<string> arguments) { }
    public override bool Autostart { get; set; }

    sealed class NoVolume : Volume
    {
        public override bool Available => false;
        public override Change Sample() => Change.None;
        public override void Step(int direction) { }
        public override void ToggleMute() { }
    }

    sealed class NoMedia : MediaService
    {
        public override Task StartAsync() => Task.CompletedTask;
        public override void PlayPause() { }
        public override void Next() { }
        public override void Previous() { }
        protected override void SeekCore(TimeSpan to) { }
    }
}
