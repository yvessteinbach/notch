using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace Notch;

/// <summary>The settings page. Everything applies immediately and is saved right away.</summary>
internal sealed partial class NotchWindow
{
    void InitSettings()
    {
        BuildSettings();
        Lang.Changed += Relabel;
    }

    void OnSettings(object? s, RoutedEventArgs e) => Select(_page == Page.Settings ? Page.Home : Page.Settings);

    void BuildSettings()
    {
        SettingsList.Children.Clear();

        var choices = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (code, name) in Lang.All.Select(l => ((string?)l.Code, l.Name)).Prepend((null, T("Automatic"))))
        {
            var b = new RadioButton
            {
                Theme = ThemeOf("Segment"),
                GroupName = "lang",
                Content = name,
                IsChecked = _settings.Language == code,
            };
            if (code == null)
                ToolTip.SetTip(b, T("Same as the system"));
            b.IsCheckedChanged += (_, _) =>
            {
                if (b.IsChecked == true && _settings.Language != code)
                    SetLanguage(code);
            };
            choices.Children.Add(b);
        }
        Row(
            T("Language"),
            new Border
            {
                CornerRadius = new(15),
                Background = Res("Raised"),
                Padding = new(2),
                Child = choices,
            }
        );

        Switch(
            T("Show music and timer when collapsed"),
            _settings.ShowLive,
            v =>
            {
                _settings.ShowLive = v;
                UpdateNotch();
            }
        );
        Switch(
            T("Show volume, battery etc. in the notch"),
            _settings.ShowHuds,
            v =>
            {
                _settings.ShowHuds = v;
                UpdateVolumeKeys();
            }
        );
        Switch(T("Notify when Claude or ChatGPT is done"), _settings.ShowAgents, v => _settings.ShowAgents = v);
        Switch(
            T("Record the clipboard"),
            _settings.RecordClipboard,
            v =>
            {
                _settings.RecordClipboard = v;
                RefreshClips();
            }
        );
        Switch(OperatingSystem.IsWindows() ? T("Start with Windows") : T("Start at login"), Os.Autostart, v => Os.Autostart = v);

        Grid Row(string text, Control control)
        {
            control.HorizontalAlignment = HorizontalAlignment.Right;
            control.VerticalAlignment = VerticalAlignment.Center;
            var row = new Grid
            {
                Height = 40,
                Background = Brushes.Transparent,
                Children =
                {
                    new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center },
                    control,
                },
            };
            SettingsList.Children.Add(row);
            return row;
        }

        void Switch(string text, bool on, Action<bool> set)
        {
            var toggle = new ToggleButton { Theme = ThemeOf("Switch"), IsChecked = on };
            Avalonia.Automation.AutomationProperties.SetName(toggle, text);
            toggle.Click += (_, _) => Apply();
            // The whole row toggles, not just the small switch.
            var row = Row(text, toggle);
            row.Cursor = Hand;
            row.PointerReleased += (_, e) =>
            {
                if (e.InitialPressMouseButton != MouseButton.Left || !Over(row, e) || toggle.IsPointerOver)
                    return;
                toggle.IsChecked = toggle.IsChecked != true;
                Apply();
            };

            void Apply()
            {
                set(toggle.IsChecked == true);
                _settings.Save();
            }
        }
    }

    internal void SetLanguage(string? code)
    {
        _settings.Language = code;
        _settings.Save();
        Lang.Use(code);
    }

    /// <summary>Texts in XAML follow the language on their own, everything else is rebuilt here.</summary>
    void Relabel()
    {
        BuildGrid();
        ClipList.ItemsSource = null;
        ClipList.ItemsSource = Clips.Items;
        Refresh();
        // Only after the click, otherwise the button handling it would vanish.
        Avalonia.Threading.Dispatcher.UIThread.Post(BuildSettings);
    }
}
