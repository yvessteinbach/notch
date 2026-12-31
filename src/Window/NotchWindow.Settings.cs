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
        LayoutSection.IsCheckedChanged += (_, _) =>
        {
            LayoutList.IsVisible = LayoutSection.IsChecked == true;
            SettingsList.IsVisible = !LayoutList.IsVisible;
            SettingsPage.Offset = default;
        };
        Lang.Changed += Relabel;
        Updates.Changed += RefreshUpdate;
        Updates.Found += version => Notify("update", "\uE896", T("Notch {0} is available", version), 8, () => Updates.Latest != null);
    }

    void OnSettings(object? s, RoutedEventArgs e) => Select(_page == Page.Settings ? VisibleTab(_basePage) : Page.Settings);

    void BuildSettings()
    {
        SettingsList.Children.Clear();
        _installButton = Os.InstallLocation != null && !Os.IsInstalled ? new Button { Theme = ThemeOf("TextButton") } : null;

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
        Switch(T("Look for updates at startup"), _settings.CheckUpdates, v => _settings.CheckUpdates = v);

        if (_installButton != null)
        {
            _installButton.Click += (_, _) =>
            {
                if (Directory.Exists(Os.InstallLocation))
                    Os.Open(Path.GetDirectoryName(Os.InstallLocation)!);
                else
                    _ = Updates.InstallCopyAsync();
            };
            _installText = (TextBlock)Row("", _installButton).Children[0];
        }
        _updateButton = new() { Theme = ThemeOf("TextButton") };
        _updateButton.Click += (_, _) => _ = Updates.Latest == null ? Updates.CheckAsync() : Updates.InstallAsync();
        _releasesButton = new() { Theme = ThemeOf("QuietButton"), Content = T("Releases") };
        _releasesButton.Click += (_, _) => Os.Open(Updates.Page);
        _updateText = (TextBlock)
            Row(
                "",
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    Children = { _releasesButton, _updateButton },
                }
            ).Children[0];
        RefreshUpdate();

        if (_page == Page.Settings)
        {
            FlyoutTitle.Text = T("Settings");
            BuildLayout();
        }
    }

    bool _updatingTabs;
    RadioButton[] Tabs => [HomeTab, ShelfTab, ClipboardTab, FocusTab];

    Page VisibleTab(Page preferred)
    {
        var visible = Enum.GetValues<Page>().Where(p => p < Page.Picker && !_settings.HiddenTabs.Contains(p.ToString())).ToArray();
        if (visible.Length == 0)
        {
            _settings.HiddenTabs.Remove(nameof(Page.Home));
            return Page.Home;
        }
        return visible.Contains(preferred) ? preferred : visible[0];
    }

    void ShowTabs()
    {
        _updatingTabs = true;
        var tabs = Tabs;
        for (var i = 0; i < tabs.Length; i++)
        {
            tabs[i].IsVisible = !_settings.HiddenTabs.Contains(((Page)i).ToString());
            tabs[i].IsChecked = i == (int)_basePage;
        }
        _updatingTabs = false;
    }

    void BuildLayout()
    {
        LayoutList.Children.Clear();
        foreach (var page in new[] { Page.Home, Page.Shelf, Page.Clipboard, Page.Focus })
        {
            var key = page.ToString();
            Switch(
                T(key),
                !_settings.HiddenTabs.Contains(key),
                on =>
                {
                    if (on)
                        _settings.HiddenTabs.Remove(key);
                    else
                        _settings.HiddenTabs.Add(key);
                    _basePage = VisibleTab(_basePage);
                    ShowTabs();
                    ShowPages();
                    UpdateNotch();
                    BuildLayout();
                },
                LayoutList
            );
            if (Tabs.Count(t => t.IsVisible) == 1 && Tabs[(int)page].IsVisible)
                LayoutList.Children[^1].IsEnabled = false;
        }
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var edit = new Button { Content = T("Edit widgets"), Theme = ThemeOf("TextButton") };
        var slot = _board.Free().FirstOrDefault(-1);
        var add = new Button
        {
            Content = slot < 0 ? T("Grid full") : T("Add widget"),
            Theme = ThemeOf("TextButton"),
            IsEnabled = slot >= 0,
        };
        edit.Click += (_, _) =>
        {
            EnableHome();
            Select(Page.Home);
            EditMode(true);
        };
        add.Click += (_, _) =>
        {
            EnableHome();
            _slot = slot;
            Select(Page.Picker);
        };
        actions.Children.Add(edit);
        actions.Children.Add(add);
        Row(T("Widgets"), actions, LayoutList);

        void EnableHome()
        {
            if (_settings.HiddenTabs.Remove(nameof(Page.Home)))
                _settings.Save();
        }
    }

    Grid Row(string text, Control control, StackPanel? list = null)
    {
        control.HorizontalAlignment = HorizontalAlignment.Right;
        control.VerticalAlignment = VerticalAlignment.Center;
        var row = new Grid
        {
            Height = list == null && _installButton != null ? 36 : 40,
            Background = Brushes.Transparent,
            Children =
            {
                new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center },
                control,
            },
        };
        (list ?? SettingsList).Children.Add(row);
        return row;
    }

    void Switch(string text, bool on, Action<bool> set, StackPanel? list = null)
    {
        var toggle = new ToggleButton { Theme = ThemeOf("Switch"), IsChecked = on };
        Avalonia.Automation.AutomationProperties.SetName(toggle, text);
        toggle.Click += (_, _) => Apply();
        // The whole row toggles, not just the small switch.
        var row = Row(text, toggle, list);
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

    TextBlock? _installText;
    Button? _installButton,
        _releasesButton;
    TextBlock? _updateText;
    Button? _updateButton;

    void RefreshUpdate()
    {
        if (_updateText == null || _updateButton == null)
            return;
        if (_installButton != null && _installText != null)
        {
            var exists = Directory.Exists(Os.InstallLocation);
            _installText.Text =
                exists ? T("Notch is already installed")
                : Updates.CopyFailed ? T("Could not install Notch")
                : OperatingSystem.IsMacOS() ? T("Install in ~/Applications")
                : T("Install for this user and add to Start");
            _installButton.Content =
                Updates.InstallingCopy ? T("Installing …")
                : exists ? T("Show location")
                : T("Install and restart");
            _installButton.IsEnabled = !Updates.Busy;
        }
        var (state, latest) = (Updates.State, Updates.Latest);
        _releasesButton!.IsVisible = state is UpdateState.InstallFailed or UpdateState.CheckFailed or UpdateState.NoRelease;
        _updateText.Text = state switch
        {
            UpdateState.Current => T("Notch {0} is up to date", Updates.Installed),
            UpdateState.NoRelease => T("No published release yet"),
            UpdateState.CheckFailed => T("Could not look for updates"),
            UpdateState.InstallFailed => T("The update could not be installed"),
            _ when latest != null => T("Notch {0} is available", latest.Version),
            _ => $"Notch {Updates.Installed}",
        };
        _updateButton.Content = state switch
        {
            UpdateState.Checking => T("Checking …"),
            UpdateState.Loading => T("Loading … {0}", Percent(Updates.Percent)),
            UpdateState.Installing => T("Installing …"),
            _ when latest == null => T("Check now"),
            _ when latest.Url == null || latest.Sha256 == null => T("Download"),
            UpdateState.InstallFailed => T("Retry"),
            _ => T("Update and restart"),
        };
        _updateButton.IsEnabled = !Updates.Busy;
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
