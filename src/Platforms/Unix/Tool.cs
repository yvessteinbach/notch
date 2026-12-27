using System.Diagnostics;
using Avalonia.Threading;

namespace Notch;

/// <summary>Small helpers for the command-line tools both systems ship with.</summary>
internal static class Tool
{
    static readonly List<Process> Following = [];

    static Tool() =>
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            lock (Following)
                foreach (var p in Following)
                    try
                    {
                        p.Kill();
                    }
                    catch (InvalidOperationException) { }
        };

    static ProcessStartInfo Info(string file, string[] args)
    {
        var i = new ProcessStartInfo(file)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var a in args)
            i.ArgumentList.Add(a);
        i.Environment["LC_ALL"] = "C.UTF-8";
        return i;
    }

    /// <summary>Starts a program without waiting for it.</summary>
    public static bool Start(string file, string[] args, string? folder = null)
    {
        try
        {
            var i = new ProcessStartInfo(file) { UseShellExecute = false };
            foreach (var a in args)
                i.ArgumentList.Add(a);
            if (folder != null)
                i.WorkingDirectory = folder;
            return Process.Start(i) != null;
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            Log.Write(file, e);
            return false;
        }
    }

    /// <summary>Output of a short command, empty on failure. Do not call this on the UI timer.</summary>
    public static async Task<string> Output(string file, params string[] args)
    {
        try
        {
            using var p = Process.Start(Info(file, args))!;
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            _ = p.StandardError.ReadToEndAsync();
            try
            {
                var text = await p.StandardOutput.ReadToEndAsync(stop.Token);
                await p.WaitForExitAsync(stop.Token);
                return p.ExitCode == 0 ? text : "";
            }
            catch (OperationCanceledException)
            {
                p.Kill();
                return "";
            }
        }
        catch (Exception e)
        {
            Log.Write(file, e);
            return "";
        }
    }

    /// <summary>Runs a program alongside and reports every line on the UI thread. If it exits, it is retried after a pause.</summary>
    public static async void Follow(string file, string[] args, Action<string> line)
    {
        for (var tries = 0; tries < 5; tries++)
        {
            try
            {
                using var p = Process.Start(Info(file, args))!;
                lock (Following)
                    Following.Add(p);
                _ = p.StandardError.ReadToEndAsync();
                while (await p.StandardOutput.ReadLineAsync() is { } text)
                    if (text != "")
                        Dispatcher.UIThread.Post(() => line(text));
                lock (Following)
                    Following.Remove(p);
            }
            catch (Exception e)
            {
                Log.Write(file, e);
                return;
            }
            await Task.Delay(5000);
        }
    }

    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };

    /// <summary>Cover from a file or an address given by the player.</summary>
    public static async Task<Stream?> Picture(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var u))
            return null;
        try
        {
            return u.IsFile ? new MemoryStream(await File.ReadAllBytesAsync(u.LocalPath))
                : u.Scheme == "https" ? new MemoryStream(await Http.GetByteArrayAsync(u))
                : null;
        }
        catch (Exception e)
        {
            Log.Write("Loading a cover", e);
            return null;
        }
    }
}
