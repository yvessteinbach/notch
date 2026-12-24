using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace Notch;

/// <summary>Die Seite mit den Einstellungen. Alles wirkt sofort und wird gleich gespeichert.</summary>
internal sealed partial class NotchWindow
{
    internal const int PageSettings = 6;

    void InitSettings()
    {
        BuildSettings();
        Lang.Changed += Relabel;
    }

    void OnSettings(object? s, RoutedEventArgs e) => Select(_tab == PageSettings ? 0 : PageSettings);

    void BuildSettings()
    {
        SettingsList.Children.Clear();

        var choices = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (code, name) in Lang.All.Select(l => ((string?)l.Code, l.Name)).Prepend((null, T("Automatisch"))))
        {
            var b = new RadioButton { Theme = ThemeOf("Segment"), GroupName = "lang", Content = name, IsChecked = _settings.Language == code };
            if (code == null) ToolTip.SetTip(b, T("Wie das System"));
            b.IsCheckedChanged += (_, _) => { if (b.IsChecked == true && _settings.Language != code) SetLanguage(code); };
            choices.Children.Add(b);
        }
        Row(T("Sprache"), new Border { CornerRadius = new(15), Background = Res("Raised"), Padding = new(2), Child = choices });

        Switch(T("Musik und Timer eingeklappt zeigen"), _settings.ShowLive, v => { _settings.ShowLive = v; Layout_(); });
        Switch(T("Lautstärke, Akku usw. in der Notch zeigen"), _settings.ShowHuds, v => { _settings.ShowHuds = v; UpdateVolumeKeys(); });
        Switch(T("Melden, wenn Claude oder ChatGPT fertig ist"), _settings.ShowAgents, v => _settings.ShowAgents = v);
        Switch(T("Zwischenablage aufzeichnen"), _settings.RecordClipboard, v => { _settings.RecordClipboard = v; RefreshClips(); });
        Switch(OperatingSystem.IsWindows() ? T("Mit Windows starten") : T("Beim Anmelden starten"), System_.Autostart, v => System_.Autostart = v);

        Grid Row(string text, Control control)
        {
            control.HorizontalAlignment = HorizontalAlignment.Right;
            control.VerticalAlignment = VerticalAlignment.Center;
            var row = new Grid { Height = 40, Background = Brushes.Transparent, Children = { new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center }, control } };
            SettingsList.Children.Add(row);
            return row;
        }

        void Switch(string text, bool on, Action<bool> set)
        {
            var toggle = new ToggleButton { Theme = ThemeOf("Switch"), IsChecked = on };
            Avalonia.Automation.AutomationProperties.SetName(toggle, text);
            toggle.Click += (_, _) => Apply();
            // Die ganze Zeile schaltet um, nicht nur der kleine Schalter.
            var row = Row(text, toggle);
            row.Cursor = Hand;
            row.PointerReleased += (_, e) => { if (e.InitialPressMouseButton != MouseButton.Left || !Over(row, e) || toggle.IsPointerOver) return; toggle.IsChecked = toggle.IsChecked != true; Apply(); };

            void Apply() { set(toggle.IsChecked == true); _settings.Save(); }
        }
    }

    internal void SetLanguage(string? code)
    {
        _settings.Language = code;
        _settings.Save();
        Lang.Use(code);
    }

    /// <summary>Texte im XAML wechseln von selbst, alles andere entsteht hier neu.</summary>
    void Relabel()
    {
        BuildGrid();
        ClipList.ItemsSource = null;
        ClipList.ItemsSource = Clips.Items;
        Refresh();
        // Erst nach dem Klick, sonst verschwindet der Knopf, der ihn gerade verarbeitet.
        Avalonia.Threading.Dispatcher.UIThread.Post(BuildSettings);
    }
}
