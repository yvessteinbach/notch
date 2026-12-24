using System.Windows;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Notch;

public partial class App : System.Windows.Application
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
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
        BuildTray(settings, window);
    }

    void BuildTray(Settings settings, NotchWindow window)
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Notch öffnen", null, (_, _) => window.OpenPinned(0));
        menu.Items.Add(new Forms.ToolStripSeparator());
        Toggle("Musik und Timer eingeklappt zeigen", () => settings.ShowLive, v => { settings.ShowLive = v; settings.Save(); window.Refresh(); });
        Toggle("Lautstärke, Akku usw. in der Notch zeigen", () => settings.ShowHuds, v => { settings.ShowHuds = v; settings.Save(); window.UpdateVolumeKeys(); });
        Toggle("Melden, wenn Claude oder ChatGPT fertig ist", () => settings.ShowAgents, v => { settings.ShowAgents = v; settings.Save(); });
        Toggle("Zwischenablage aufzeichnen", () => settings.RecordClipboard, v => { settings.RecordClipboard = v; settings.Save(); window.Refresh(); });
        Toggle("Mit Windows starten", IsAutostart, SetAutostart);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Beenden", null, (_, _) => { _tray!.Visible = false; window.Close(); Shutdown(); });

        void Toggle(string text, Func<bool> get, Action<bool> set)
        {
            var item = new Forms.ToolStripMenuItem(text) { Checked = get() };
            item.Click += (_, _) => { set(!get()); item.Checked = get(); };
            menu.Items.Add(item);
        }

        using var icon = GetResourceStream(new Uri("pack://application:,,,/notch.ico")).Stream;
        _tray = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(icon), Text = "Notch", Visible = true, ContextMenuStrip = menu };
        _tray.MouseClick += (_, x) => { if (x.Button == Forms.MouseButtons.Left) window.OpenPinned(0); };
    }

    static bool IsAutostart()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue("Notch") is string s && s.Trim('"').Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
    }

    static void SetAutostart(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) key.SetValue("Notch", $"\"{Environment.ProcessPath}\"");
        else key.DeleteValue("Notch", false);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        base.OnExit(e);
    }
}
