using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Notch;

internal sealed partial class App : Application
{
    public static Color BrandColor { get; } = Color.FromRgb(0xA6, 0xCD, 0xEA);
    TrayIcon? _tray;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
#if WINDOWS_APP
        // Windows has separate cuts for small and large text.
        Resources["Ui"] = new FontFamily("Segoe UI Variable Text, Segoe UI");
        Resources["Display"] = new FontFamily("Segoe UI Variable Display, Segoe UI");
#else
        // The default font differs per system (Helvetica on macOS), so Inter is bundled.
        Resources["Ui"] = Resources["Display"] = new FontFamily("fonts:Inter#Inter, $Default");
#endif
    }

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
            return;
        Dispatcher.UIThread.UnhandledException += (_, x) =>
        {
            Log.Write("Unexpected error", x.Exception);
            x.Handled = true;
        };

        if (desktop.Args is ["--selftest", var folder, .. var rest])
        {
            Anim.Enabled = false;
            Dispatcher.UIThread.Post(() =>
            {
                if (rest.Contains("--sound"))
                    SelfTest.Sound(folder);
                else
                    SelfTest.Run(folder, rest);
            });
            return;
        }

        if (desktop.Args is ["--screenshots", var target, var what])
        {
            Dispatcher.UIThread.Post(() => Screenshots.Run(target, what == "demo"));
            return;
        }

        var window = new NotchWindow(Settings.Load());
        // Do not register this as the main window: Avalonia would show it a second time and bring it to the front.
        window.Show();
        BuildTray(window, desktop);
    }

    void BuildTray(NotchWindow window, IClassicDesktopStyleApplicationLifetime desktop)
    {
        NativeMenuItem open = new(),
            settings = new(),
            quit = new();
        open.Click += (_, _) => window.OpenPinned(Page.Home);
        settings.Click += (_, _) => window.OpenPinned(Page.Settings);
        quit.Click += (_, _) => Quit();
        window.Updates.Restarting += Quit;
        Label();
        Lang.Changed += Label;

        _tray = new()
        {
            Icon = new(AssetLoader.Open(new("avares://Notch/assets/notch.ico"))),
            ToolTipText = "Notch",
            Menu = new() { Items = { open, settings, new NativeMenuItemSeparator(), quit } },
        };
        _tray.Clicked += (_, _) => window.OpenPinned(Page.Home);
        TrayIcon.SetIcons(this, [_tray]);

        void Quit()
        {
            _tray!.IsVisible = false;
            window.Close();
            desktop.Shutdown();
        }

        void Label() => (open.Header, settings.Header, quit.Header) = (T("Open Notch"), T("Settings"), T("Quit"));
    }
}
