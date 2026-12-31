using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;

namespace Notch;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var restoreLogin = false;
        // Started by an update: the previous version has to quit first, otherwise there would be two.
        if (args is ["--updated", var previous, .. var rest])
        {
            WaitFor(previous);
            restoreLogin = rest is ["--restore-login", ..];
            args = restoreLogin ? rest[1..] : rest;
        }
        var test = args is ["--selftest" or "--screenshots", ..];
        // With its own data folder, a second Notch runs independently of the first. Handy for trying things out.
        var own = args is ["--data", _, ..];
        if (own)
            Settings.Folder = Path.GetFullPath(args[1]);
        // On macOS and Linux the name would otherwise be scoped to one terminal, and with the prefix to all users.
        using var single = new Mutex(
            true,
            OperatingSystem.IsWindows() ? "Notch-6f1d2c" : $"Global\\Notch-6f1d2c-{Environment.UserName}",
            out var first
        );
        if (!first && !test && !own)
            return 0;
        if (!test)
        {
            Updates.Arguments = args;
            Updates.CleanUp();
            if (restoreLogin)
            {
                try
                {
                    Platform.Current.Autostart = true;
                }
                catch (Exception e)
                {
                    Log.Write("Updating login item", e);
                }
            }
        }
        return Build(test).StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
    }

    static void WaitFor(string id)
    {
        try
        {
            using var p = Process.GetProcessById(int.Parse(id));
            p.WaitForExit(15000);
        }
        // It is already gone.
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or FormatException) { }
    }

    static AppBuilder Build(bool test)
    {
        var app = AppBuilder.Configure<App>().With(new MacOSPlatformOptions { ShowInDock = false });
#if !WINDOWS_APP
        app = app.WithInterFont();
#endif
        // The self-test renders without a display, so it also runs on a server.
        return test ? app.UseSkia().UseHarfBuzz().UseHeadless(new() { UseHeadlessDrawing = false }) : app.UsePlatformDetect();
    }
}
