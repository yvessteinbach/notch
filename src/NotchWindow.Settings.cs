using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Brushes = System.Windows.Media.Brushes;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;
using RadioButton = System.Windows.Controls.RadioButton;

namespace Notch;

/// <summary>Die Seite mit den Einstellungen. Alles wirkt sofort und wird gleich gespeichert.</summary>
public partial class NotchWindow
{
    internal const int PageSettings = 6;

    void InitSettings()
    {
        BuildSettings();
        Lang.Changed += Relabel;
    }

    void OnSettings(object s, RoutedEventArgs e) => Select(_tab == PageSettings ? 0 : PageSettings);

    void BuildSettings()
    {
        SettingsList.Children.Clear();

        var choices = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (code, name) in Lang.All.Select(l => ((string?)l.Code, l.Name)).Prepend((null, T("Automatisch"))))
        {
            var b = new RadioButton { Style = (Style)FindResource("Segment"), GroupName = "lang", Content = name, IsChecked = _settings.Language == code, ToolTip = code == null ? T("Wie Windows") : null };
            b.Checked += (_, _) => SetLanguage(code);
            choices.Children.Add(b);
        }
        Row(T("Sprache"), new Border { CornerRadius = new(15), Background = Res("Raised"), Padding = new(2), Child = choices });

        Switch(T("Musik und Timer eingeklappt zeigen"), _settings.ShowLive, v => { _settings.ShowLive = v; Layout_(); });
        Switch(T("Lautstärke, Akku usw. in der Notch zeigen"), _settings.ShowHuds, v => { _settings.ShowHuds = v; UpdateVolumeKeys(); });
        Switch(T("Melden, wenn Claude oder ChatGPT fertig ist"), _settings.ShowAgents, v => _settings.ShowAgents = v);
        Switch(T("Zwischenablage aufzeichnen"), _settings.RecordClipboard, v => { _settings.RecordClipboard = v; RefreshClips(); });
        Switch(T("Mit Windows starten"), Autostart.On, v => Autostart.On = v);

        Grid Row(string text, FrameworkElement control)
        {
            control.HorizontalAlignment = HorizontalAlignment.Right;
            control.VerticalAlignment = VerticalAlignment.Center;
            var row = new Grid { Height = 40, Background = Brushes.Transparent, Children = { new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center }, control } };
            SettingsList.Children.Add(row);
            return row;
        }

        void Switch(string text, bool on, Action<bool> set)
        {
            var toggle = new ToggleButton { Style = (Style)FindResource("Switch"), IsChecked = on };
            System.Windows.Automation.AutomationProperties.SetName(toggle, text);
            toggle.Click += (_, _) => Apply();
            // Die ganze Zeile schaltet um, nicht nur der kleine Schalter.
            var row = Row(text, toggle);
            row.Cursor = System.Windows.Input.Cursors.Hand;
            row.MouseLeftButtonUp += (_, _) => { toggle.IsChecked = toggle.IsChecked != true; Apply(); };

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
        ClipList.Items.Refresh();
        Refresh();
        // Erst nach dem Klick, sonst verschwindet der Knopf, der ihn gerade verarbeitet.
        Dispatcher.InvokeAsync(BuildSettings);
    }
}
