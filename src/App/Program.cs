using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;

namespace Notch;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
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
        return Build(test).StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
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
