using System.Windows;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Notch;

public partial class App : System.Windows.Application
{
    Mutex? _single;
    Forms.NotifyIcon? _tray;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, x) => { Log.Write("Unerwarteter Fehler", x.Exception); x.Handled = true; };

        if (e.Args is ["--selftest", var folder, .. var rest])
        {
            if (rest.Contains("--ton")) SelfTest.Sound(folder);
            else SelfTest.Run(folder, rest.Where(x => x is "--claude" or "--chatgpt").Select(x => x[2..]).ToArray());
            return;
        }

        _single = new Mutex(true, "Notch-6f1d2c", out var first);
        if (!first) { Shutdown(); return; }

        var settings = Settings.Load();
        var window = new NotchWindow(settings);
        window.Show();
        BuildTray(window);
    }

    void BuildTray(NotchWindow window)
    {
        var menu = new Forms.ContextMenuStrip();
        var open = menu.Items.Add("", null, (_, _) => window.OpenPinned(0));
        var settings = menu.Items.Add("", null, (_, _) => window.OpenPinned(NotchWindow.PageSettings));
        menu.Items.Add(new Forms.ToolStripSeparator());
        var quit = menu.Items.Add("", null, (_, _) => { _tray!.Visible = false; window.Close(); Shutdown(); });
        Label();
        Lang.Changed += Label;

        using var icon = GetResourceStream(new Uri("pack://application:,,,/notch.ico")).Stream;
        _tray = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(icon), Text = "Notch", Visible = true, ContextMenuStrip = menu };
        _tray.MouseClick += (_, x) => { if (x.Button == Forms.MouseButtons.Left) window.OpenPinned(0); };

        void Label() => (open.Text, settings.Text, quit.Text) = (T("Notch öffnen"), T("Einstellungen"), T("Beenden"));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        base.OnExit(e);
    }
}

/// <summary>Eintrag im Autostart von Windows. Gilt nur, wenn er auf genau diese Datei zeigt.</summary>
internal static class Autostart
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool On
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue("Notch") is string s && s.Trim('"').Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue("Notch", $"\"{Environment.ProcessPath}\"");
            else key.DeleteValue("Notch", false);
        }
    }
}
