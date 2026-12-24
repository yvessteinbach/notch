using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Notch;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var test = args is ["--selftest", ..];
        // Mit eigenem Ordner läuft eine zweite Notch unabhängig neben der ersten, praktisch zum Ausprobieren.
        var own = args is ["--ordner", _, ..];
        if (own) Settings.Folder = Path.GetFullPath(args[1]);
        // Auf Mac und Linux gilt der Name sonst nur je Terminal, dafür aber für alle Benutzer.
        using var single = new Mutex(true, OperatingSystem.IsWindows() ? "Notch-6f1d2c" : $"Global\\Notch-6f1d2c-{Environment.UserName}", out var first);
        if (!first && !test && !own) return 0;
        return Build(test).StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
    }

    static AppBuilder Build(bool test)
    {
        var app = AppBuilder.Configure<App>().With(new MacOSPlatformOptions { ShowInDock = false });
#if !WINDOWS_APP
        app = app.WithInterFont();
#endif
        // Der Selbsttest zeichnet ohne Bildschirm, darum läuft er auch auf einem Server.
        return test ? app.UseSkia().UseHarfBuzz().UseHeadless(new() { UseHeadlessDrawing = false }) : app.UsePlatformDetect();
    }
}

internal sealed partial class App : Application
{
    TrayIcon? _tray;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
#if WINDOWS_APP
        // Windows hat eigene Schnitte für kleine und grosse Texte.
        Resources["Ui"] = new FontFamily("Segoe UI Variable Text, Segoe UI");
        Resources["Display"] = new FontFamily("Segoe UI Variable Display, Segoe UI");
#else
        // Die Standardschrift wäre auf jedem System eine andere, auf dem Mac Helvetica. Inter liegt darum bei.
        Resources["Ui"] = Resources["Display"] = new FontFamily("fonts:Inter#Inter, $Default");
#endif
    }

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;
        Dispatcher.UIThread.UnhandledException += (_, x) => { Log.Write("Unerwarteter Fehler", x.Exception); x.Handled = true; };

        if (desktop.Args is ["--selftest", var folder, .. var rest])
        {
            Anim.Enabled = false;
            Dispatcher.UIThread.Post(() => { if (rest.Contains("--ton")) SelfTest.Sound(folder); else SelfTest.Run(folder, rest); });
            return;
        }

        var window = new NotchWindow(Settings.Load());
        // Nicht als Hauptfenster melden: Avalonia würde es sonst noch einmal selbst anzeigen und in den Vordergrund holen.
        window.Show();
        BuildTray(window, desktop);
    }

    void BuildTray(NotchWindow window, IClassicDesktopStyleApplicationLifetime desktop)
    {
        NativeMenuItem open = new(), settings = new(), quit = new();
        open.Click += (_, _) => window.OpenPinned(0);
        settings.Click += (_, _) => window.OpenPinned(NotchWindow.PageSettings);
        quit.Click += (_, _) => { _tray!.IsVisible = false; window.Close(); desktop.Shutdown(); };
        Label();
        Lang.Changed += Label;

        _tray = new() { Icon = new(AssetLoader.Open(new("avares://Notch/notch.ico"))), ToolTipText = "Notch", Menu = new() { Items = { open, settings, new NativeMenuItemSeparator(), quit } } };
        _tray.Clicked += (_, _) => window.OpenPinned(0);
        TrayIcon.SetIcons(this, [_tray]);

        void Label() => (open.Header, settings.Header, quit.Header) = (T("Notch öffnen"), T("Einstellungen"), T("Beenden"));
    }
}
