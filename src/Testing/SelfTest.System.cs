using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Notch;

/// <summary>Displays, languages, icons and what the platforms read.</summary>
internal sealed partial class SelfTest
{
    async Task Huds()
    {
        // System displays
        _window.Collapse();
        foreach (
            var (name, hud) in new (string, NotchWindow.Hud)[]
            {
                ("volume", NotchWindow.VolumeHud(64, false)),
                ("full", NotchWindow.VolumeHud(100, false)),
                ("muted", NotchWindow.VolumeHud(30, true)),
                ("brightness", new("\uE706", "Brightness", "80", 0.8)),
                ("charging", NotchWindow.PowerHud(false, true, 82, 82)!),
                ("on-battery", NotchWindow.PowerHud(true, false, 82, 82)!),
                ("low", NotchWindow.PowerHud(false, false, 21, 20)!),
                ("caps", new("\uE72E", "Caps Lock", "On")),
                ("device", new("\uE7F6", "WH-1000XM4", "38 %")),
            }
        )
        {
            _window.ShowHud(hud);
            Shot("hud-" + name);
        }
        _window.Open(Page.Home);
        _window.ShowHud(NotchWindow.VolumeHud(64, false));
        Shot("hud-open");
        Check("HUD: replaces the clock while open", _window.HudOpen.IsVisible && _window.Status.Opacity == 0);
        _window.ShowHud(NotchWindow.PowerHud(false, true, 82, 82)!);
        Shot("hud-open-charging");
        await Task.Delay(2900);
        Check("HUD: disappears by itself", _window.HudOpen.IsVisible == false && _window.Status.Opacity == 1);
        Check(
            "HUD: battery reports only changes and thresholds",
            NotchWindow.PowerHud(false, false, 20, 19) == null
                && NotchWindow.PowerHud(true, true, 80, 81) == null
                && NotchWindow.PowerHud(false, false, 11, 9)?.Text == "Battery low"
                && NotchWindow.PowerHud(true, true, 99, 100)?.Text == "Fully charged"
        );
        Check(
            "Volume: steps of two like Windows",
            Volume.Next(50, 1) == 52
                && Volume.Next(51, 1) == 52
                && Volume.Next(51, -1) == 50
                && Volume.Next(50, -1) == 48
                && Volume.Next(100, 1) == 100
                && Volume.Next(0, -1) == 0
        );
        Check(
            "Volume: device name",
            Volume.Friendly("Speakers", "Realtek(R) Audio") == "Speakers" && Volume.Friendly("Headphones", "WH-1000XM4") == "WH-1000XM4"
        );
        _log.Add($"     Device: {_window.Volume.Device}, {_window.Volume.Percent} %, muted: {_window.Volume.Muted}");
    }

    /// <summary>Every battery state in one sheet, four times enlarged.</summary>
    Task BatteryIcons()
    {
        Check(
            "Battery: colours by charge and battery saver",
            BatteryIcon.ColorOf(1, false) == BatteryIcon.ColorOf(0.1, false)
                && BatteryIcon.ColorOf(0.09, true) == BatteryIcon.ColorOf(0.05, false)
                && new[] { BatteryIcon.ColorOf(1, false), BatteryIcon.ColorOf(0.2, true), BatteryIcon.ColorOf(0.09, false) }
                    .Distinct()
                    .Count() == 3
        );
        var states = new StackPanel { Background = Brushes.Black };
        foreach (
            var (level, saver, plugged) in new[]
            {
                (1, false, false),
                (0.6, false, false),
                (0.2, true, false),
                (0.09, true, false),
                (0.02, false, false),
                (1, false, true),
                (0.4, false, true),
                (0.2, true, true),
                (0.05, false, true),
            }
        )
        {
            var icon = new BatteryIcon
            {
                Width = 27,
                Height = 13,
                Margin = new(6, 4, 6, 4),
            };
            icon.Show(level, saver, plugged);
            states.Children.Add(icon);
        }
        Sheet(states, new(39, 189), 4, "battery");
        return Task.CompletedTask;
    }

    async Task Languages()
    {
        Directory.CreateDirectory(Path.Combine(_data, "Photos", "empty"));
        Directory.CreateDirectory(Path.Combine(_data, "b"));
        var a = Path.Combine(_data, "Quote.txt");
        File.WriteAllText(a, "one");
        var a2 = Path.Combine(_data, "b", "Quote.txt");
        File.WriteAllText(a2, "two");
        File.WriteAllText(Path.Combine(_data, "Photos", "x.txt"), "three");
        var pic = Path.Combine(_data, "Wallpaper.png");
        var cover = Picture.Cover();
        cover.Save(pic, new PngBitmapEncoderOptions());
        var m = _window.Media;
        m.HasMedia = m.IsPlaying = m.CanSeek = true;
        m.Cover = cover;
        m.Duration = TimeSpan.FromSeconds(247);
        m.Position = TimeSpan.FromSeconds(92);
        foreach (var t in new[] { "dotnet publish -c Release", "https://avaloniaui.net/" })
            _window.Clips.Add(new() { Text = t });
        var soon = DateTimeOffset.Now.AddHours(2);
        // Language: every page in German, which reveals every text without a translation
        _window.Open(Page.Settings);
        Shot("25-settings");
        Check(
            "Language: starts in English",
            (string?)_window.HomeTab.Content == "Home"
                && _window.SettingsList.Children.Count
                    == (Platform.Current.InstallLocation != null && !Platform.Current.IsInstalled ? 9 : 8)
        );
        _window.SetLanguage("de");
        await Task.Delay(100);
        Shot("de-settings");
        Check(
            "Language: switches immediately and is saved",
            (string?)_window.HomeTab.Content == "Start"
                && Settings.Load().Language == "de"
                && _window.SettingsList.Children[0] is Grid first
                && first.Children[0] is TextBlock { Text: "Sprache" }
        );
        foreach (var state in Enum.GetValues<UpdateState>())
        foreach (var url in new[] { null, "https://example.com" })
            _window.Updates.ShowForTest(state, new(new(9, 9, 9), url, null), 42);
        Shot("de-settings-update");
        _window.AddFiles([a, pic]);
        _window.Open(Page.Shelf);
        Shot("de-shelf");
        _window.Shelf.Items.Clear();
        Shot("de-shelf-empty");
        _window.Open(Page.Clipboard);
        Shot("de-clipboard");
        _window.Clips.Items.Clear();
        Shot("de-clipboard-empty");
        _window.Open(Page.Focus);
        Shot("de-focus");
        _window.Open(Page.Picker);
        await _window.FillPicker();
        Shot("de-picker");
        _window.Open(Page.Chat);
        Shot("de-chat");
        (m.Title, m.Artist) = ("Late Night Drive", "Sample Band");
        _window.Chats[0].Limits = new(new(0.35, soon), new(0.58, soon.AddDays(2)));
        _window.Chats[0].Runs = [new("1", "Website", RunState.Busy)];
        _window.Chats[1].Limits = new(new(0.8, soon), new(0.4, soon.AddDays(3)));
        _window.Chats[1].Runs = [new("1", "Quote", RunState.Waiting)];
        for (var i = 0; i < 6; i++)
            _window.SetWidget(i, "");
        foreach (var (slot, id) in new[] { (0, "claude"), (1, "chatgpt"), (2, "date"), (3, "focus"), (4, "volume"), (5, "system") })
            _window.SetWidget(slot, id);
        _window.Open(Page.Home);
        Shot("de-home");
        foreach (var id in new[] { "claude", "chatgpt", "volume", "date", "focus", "battery", "system" })
        foreach (var (wide2, high) in new[] { (1, 1), (2, 1), (3, 1), (1, 2), (2, 2), (3, 2) })
        {
            Only(id, wide2, high);
            Shot($"de-size-{id}-{wide2}x{high}");
        }
        _window.Collapse();
        _window.ShowHud(NotchWindow.PowerHud(false, false, 21, 20)!);
        Shot("de-hud-low");
        Check(
            "Language: nothing is left untranslated" + string.Concat(Lang.Missing.Select(x => $"\n     missing: {x}")),
            Lang.Missing.Count == 0
        );
        _window.SetLanguage("en");
        Check("Language: back to English", (string?)_window.HomeTab.Content == "Home" && Widgets.NameOf("volume") == "Volume");
    }

    /// <summary>MacBook with a camera in the display: the content makes room for it.</summary>
    Task Camera()
    {
        _window.CutoutForTest(new(185, 32));
        Shot("camera-idle");
        _window.Timer.Set(TimeSpan.FromMinutes(25));
        _window.Timer.Toggle();
        Shot("camera-timer");
        _window.ShowHud(NotchWindow.VolumeHud(64, false));
        Shot("camera-volume");
        _window.Open(Page.Home);
        Settle();
        Check("Camera: tabs sit below the cutout", _window.HomeTab.TranslatePoint(default, _window)!.Value.Y >= 32);
        Shot("camera-open");
        _window.Open(Page.Chat);
        Settle();
        Check(
            "Camera: even the tallest page fits",
            _window.Full.TranslatePoint(new(0, _window.Full.Bounds.Height), _window)!.Value.Y <= _window.Height
        );

        // All icons side by side, once from the Windows font (if present) and once drawn by us.
        const string codes =
            "\uE80F\uE8B7\uE8C8\uE916\uE713\uE8D6\uF8AC\uF8AD\uF8AE\uF5B0\uE768\uE769\uE711\uE710\uE721\uE896\uE73E\uE7BA\uE8BD\uE71A\uE74A\uE72E\uE785\uE706\uE945\uE74F\uE992\uE993\uE994\uE995\uE7F5\uE7F6\uE71B\uE8A5\uE74C\uE83F\uE850\uE855";
        Check("Icons: every icon has a drawn version", codes.All(Icons.Has));
        var was = Icons.Drawn;
        foreach (var drawn in new[] { false, true })
        {
            Icons.Drawn = drawn;
            var all = new WrapPanel { Background = Brushes.Black };
            foreach (var c in codes)
                all.Children.Add(
                    new Icon
                    {
                        Code = c.ToString(),
                        FontSize = 24,
                        Width = 40,
                        Height = 40,
                        Foreground = Brushes.White,
                    }
                );
            Sheet(all, new(400, 160), 2, drawn ? "icons-drawn" : "icons-windows");
        }
        Icons.Drawn = was;
        return Task.CompletedTask;
    }

    /// <summary>What macOS and Linux read from the system, checked against samples. The Windows target does not contain these parts.</summary>
    Task Unix()
    {
#if !WINDOWS_APP
        Check("Linux: CPU times", LinuxPlatform.ParseCpu("cpu  100 0 50 800 50 0 0 0 30 0\ncpu0 1 1 1 1") == (850UL, 1000UL));
        Check(
            "Linux: memory",
            Math.Abs(LinuxPlatform.ParseMemory("MemTotal:       1000 kB\nMemFree:  10 kB\nMemAvailable:    250 kB\n") - 0.75) < 0.001
        );
        const string app = "[Desktop Entry]\nType=Application\nName=Files\nName[de]=Dateien\nIcon=nautilus\n[Desktop Action x]\nName=Neu\n";
        Check(
            "Linux: app name in the language of Notch",
            LinuxPlatform.ParseDesktop(app, "de") == ("Dateien", "nautilus")
                && LinuxPlatform.ParseDesktop(app, "fr") == ("Files", "nautilus")
        );
        Check(
            "Linux: hidden entries are left out",
            LinuxPlatform.ParseDesktop(app.Replace("Icon=", "NoDisplay=true\nIcon="), "de") == null
        );
        Check(
            "macOS: volume keys",
            Mac.VolumeKey(0x000A00) == (Hotkey.VolumeUp, true)
                && Mac.VolumeKey(0x010B00) == (Hotkey.VolumeDown, false)
                && Mac.VolumeKey(0x070A01) == (Hotkey.Mute, false)
                && Mac.VolumeKey(0x100A00) == null
        );
        Check(
            "macOS: sixteen steps up and down",
            Enumerable.Range(0, 16).All(i => MacVolume.NextStep((int)Math.Round(i * 6.25), 1) == (i + 1) / 16f)
                && Enumerable.Range(1, 16).All(i => MacVolume.NextStep((int)Math.Round(i * 6.25), -1) == (i - 1) / 16f)
        );
        const string sinks =
            "Sink #1\n\tName: hdmi\n\tDescription: HDMI\n\tMute: no\n\tVolume: front-left: 65536 / 100% / 0.00 dB\nSink #2\n\tName: usb\n\tDescription: Jabra Engage\n\tMute: yes\n\tVolume: front-left: 27525 /  42% / -22.60 dB\n\tBase Volume: 65536 / 100% / 0.00 dB\n";
        Check(
            "Linux: volume of the active device",
            LinuxVolume.Parse("usb", sinks) == new LinuxVolume.State(42, true, "usb", "Jabra Engage") && LinuxVolume.Parse("", "") == null
        );
#endif
        return Task.CompletedTask;
    }

    /// <summary><c>--sound</c> listens to the real output level for two seconds and draws the waveform frame by frame. Music has to be playing.</summary>
    public static async void Sound(string folder)
    {
        Directory.CreateDirectory(folder);
        var wave = new Waveform { Width = 21, Height = 16 };
        double loudest = 0,
            highest = 0;
        wave.Measure(new(21, 16));
        wave.Arrange(new(0, 0, 21, 16));
        using var sheet = new RenderTargetBitmap(new(1200, 96), new(384, 384));
        using (var dc = sheet.CreateDrawingContext())
        {
            dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, 300, 24));
            for (var i = 0; i < 60; i++)
            {
                var peak = Platform.Current.Peak();
                wave.Push(peak);
                (loudest, highest) = (Math.Max(loudest, peak), Math.Max(highest, wave.Highest));
                if (i % 6 == 5)
                {
                    using var shot = new RenderTargetBitmap(new(84, 64), new(384, 384));
                    shot.Render(wave);
                    dc.DrawImage(shot, new Rect(0, 0, 84, 64), new Rect(4 + i / 6 * 29, 4, 21, 16));
                }
                await Task.Delay(33);
            }
        }
        sheet.Save(Path.Combine(folder, "sound.png"), new PngBitmapEncoderOptions());
        File.WriteAllText(Path.Combine(folder, "sound.txt"), $"Loudest level {loudest:0.0000}, highest bar {highest:0.00}");
        End(0);
    }
}
