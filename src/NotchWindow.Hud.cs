using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Notch;

/// <summary>Kurze Anzeigen für das System: Lautstärke, Helligkeit, Akku, Feststelltaste und Audiogerät.</summary>
public partial class NotchWindow
{
    const int HotkeyMute = 2, HotkeyDown = 3, HotkeyUp = 4;
    const double HudBar = 142;

    /// <summary>Mit <see cref="Level"/> ein Balken, sonst Text links und Wert rechts.</summary>
    internal sealed record Hud(string Icon, string Text, string Value, double? Level = null, Brush? Accent = null, bool Dim = false);

    internal readonly Volume Volume = new();
    readonly DispatcherTimer _hudEnd = new();
    Hud? _hud;
    bool? _caps, _plugged;
    int? _brightness;
    int _charge;
    bool _volumeKeys;
    long _powerChanged;
    IntPtr _brightnessWatch;

    void InitHud()
    {
        _hudEnd.Tick += (_, _) => { _hudEnd.Stop(); _hud = null; ShowOpenHud(); Layout_(); };
        Volume.Sample();
    }

    internal void ShowHud(Hud hud)
    {
        if (!_settings.ShowHuds || _hidden) return;
        _hud = hud;
        _hudEnd.Stop();
        _hudEnd.Interval = TimeSpan.FromSeconds(hud.Level != null ? 1.6 : 2.6);
        _hudEnd.Start();
        ShowOpenHud();
        Layout_();
    }

    /// <summary>Solange die Notch offen ist, steht die Anzeige oben rechts anstelle von Akku und Uhr.</summary>
    void ShowOpenHud()
    {
        var on = _open && _hud != null && !(_editing && _tab == 0);
        HudOpen.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        Status.Visibility = on || _editing && _tab == 0 ? Visibility.Hidden : Visibility.Visible;
        if (!on || _hud is not { } h) return;
        HudIcon.Text = h.Icon; HudIcon.Foreground = h.Accent ?? Res(h.Dim ? "Muted" : "Ink");
        HudText.Text = h.Text; HudText.Visibility = h.Level == null ? Visibility.Visible : Visibility.Collapsed;
        HudTrack.Visibility = h.Level != null ? Visibility.Visible : Visibility.Collapsed;
        HudFill.Background = Res(h.Dim ? "Faint" : "Ink");
        HudValue.Text = h.Value; HudValue.Foreground = Res(h.Dim ? "Muted" : "Ink");
        HudValue.Visibility = h.Value == "" ? Visibility.Collapsed : Visibility.Visible;
        if (h.Level is { } level) Slide(HudFill, level * HudTrack.Width);
    }

    /// <summary>Anzeige in der eingeklappten Notch. Gibt die nötige Breite zurück.</summary>
    double LayoutHud(Hud h)
    {
        LiveIcon.Text = h.Icon; LiveIcon.Foreground = h.Accent ?? Res(h.Dim ? "Muted" : "Ink"); LiveIcon.Visibility = Visibility.Visible;
        LiveTime.Text = h.Value; LiveTime.Foreground = Res(h.Dim ? "Muted" : "Ink"); LiveTime.Visibility = Visibility.Visible;
        if (h.Level is { } level)
        {
            LiveBar.Visibility = Visibility.Visible;
            LiveBarFill.Background = Res(h.Dim ? "Faint" : "Ink");
            Slide(LiveBarFill, level * HudBar);
            return 42 + HudBar + 50;
        }
        LiveText.Text = h.Text; LiveText.Visibility = Visibility.Visible;
        LiveTime.Measure(new(double.PositiveInfinity, LiveHeight));
        var right = h.Value == "" ? 18 : LiveTime.DesiredSize.Width + 18;
        LiveText.Margin = new(42, 0, right, 1);
        LiveText.Measure(new(double.PositiveInfinity, LiveHeight));
        return Math.Clamp(Math.Ceiling(LiveText.DesiredSize.Width) + 2, 120, 460);
    }

    void Slide(FrameworkElement fill, double to)
    {
        var from = double.IsNaN(fill.Width) ? 0 : fill.Width;
        fill.Width = to;
        if (!IsVisible || !SystemParameters.ClientAreaAnimation) return;
        fill.BeginAnimation(WidthProperty, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(110)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
    }

    // ---------- Beobachten ----------

    void WatchSystem()
    {
        _brightnessWatch = Native.WatchBrightness(_hwnd);
        UpdateVolumeKeys();
    }

    void UnwatchSystem()
    {
        if (_brightnessWatch != IntPtr.Zero) Native.UnregisterPowerSettingNotification(_brightnessWatch);
        SetVolumeKeys(false);
    }

    /// <summary>Alle 50 ms. Der erste Durchgang merkt sich nur den Stand.</summary>
    void SampleSystem()
    {
        var change = Volume.Sample();
        if (change != Volume.Change.None) RefreshVolumeTile();
        if (change == Volume.Change.Device) { UpdateVolumeKeys(); ShowHud(new((Volume.Device.Contains("Lautsprecher") || Volume.Device.Contains("Speaker")) ? "\uE7F5" : "\uE7F6", Volume.Device, Percent(Volume.Percent))); }
        else if (change == Volume.Change.Level) ShowVolume();

        var caps = Native.CapsLock;
        if (_caps is { } was && was != caps) ShowHud(new(caps ? "\uE72E" : "\uE785", T("Feststelltaste"), caps ? T("Ein") : T("Aus"), Dim: !caps));
        _caps = caps;
        if (_ticks % 10 == 0) SamplePower();
    }

    void SamplePower()
    {
        var p = Forms.SystemInformation.PowerStatus;
        if (p.BatteryChargeStatus.HasFlag(Forms.BatteryChargeStatus.NoSystemBattery) || p.BatteryLifePercent > 1 || p.PowerLineStatus == Forms.PowerLineStatus.Unknown) return;
        var (plugged, charge) = (p.PowerLineStatus == Forms.PowerLineStatus.Online, (int)Math.Round(p.BatteryLifePercent * 100));
        if (_plugged is { } was)
        {
            if (was != plugged) _powerChanged = Environment.TickCount64;
            if (PowerHud(was, plugged, _charge, charge) is { } hud) ShowHud(hud);
        }
        (_plugged, _charge) = (plugged, charge);
    }

    /// <summary>Was der Wechsel von einem Akkustand zum nächsten zu melden hat, sonst nichts.</summary>
    internal static Hud? PowerHud(bool wasPlugged, bool plugged, int before, int now)
    {
        if (!wasPlugged && plugged) return new("\uE945", now >= 100 ? T("Am Netz") : T("Lädt"), Percent(now), Accent: Green);
        if (wasPlugged && !plugged) return new(BatteryGlyph(now), T("Akkubetrieb"), Percent(now));
        if (plugged) return before < 100 && now >= 100 ? new("\uE945", T("Vollgeladen"), Percent(100), Accent: Green) : null;
        return new[] { 20, 10, 5 }.Any(x => before > x && now <= x) ? new(BatteryGlyph(now), T("Akku fast leer"), Percent(now), Accent: Red) : null;
    }

    static string BatteryGlyph(int percent) => percent >= 95 ? "\uE83F" : ((char)(0xE850 + percent / 10)).ToString();

    void OnBrightness(int percent)
    {
        var first = _brightness == null;
        if (_brightness == percent) return;
        _brightness = percent;
        // Beim Ein- und Ausstecken wechselt Windows die Helligkeit selbst, dann zählt die Meldung zum Akku.
        if (first || Environment.TickCount64 - _powerChanged < 2500 || Forms.SystemInformation.PowerStatus.PowerLineStatus == Forms.PowerLineStatus.Online != (_plugged ?? true)) return;
        ShowHud(new("\uE706", T("Helligkeit"), percent.ToString(), percent / 100.0));
    }

    // ---------- Lautstärke ----------

    internal static Hud VolumeHud(int percent, bool muted) => new(VolumeGlyph(percent, muted), T("Lautstärke"), percent.ToString(), percent / 100.0, Dim: muted);
    static string VolumeGlyph(int percent, bool muted) => muted ? "\uE74F" : percent == 0 ? "\uE992" : percent < 34 ? "\uE993" : percent < 67 ? "\uE994" : "\uE995";

    void ShowVolume()
    {
        // Das Widget zeigt dieselbe Änderung schon.
        if (_open && _tab == 0 && _tiles.ContainsKey("volume")) return;
        ShowHud(VolumeHud(Volume.Percent, Volume.Muted));
    }

    void ChangeVolume(int direction)
    {
        if (direction == 0) Volume.ToggleMute(); else Volume.Step(direction);
        RefreshVolumeTile();
        ShowVolume();
    }

    /// <summary>
    /// Fängt die Lautstärketasten ab, damit Windows nicht zusätzlich seine eigene Anzeige einblendet.
    /// Im Vollbild ist die Notch weg, dann gehören die Tasten wieder Windows.
    /// </summary>
    internal void UpdateVolumeKeys() => SetVolumeKeys(_settings.ShowHuds && !_hidden && Volume.Available);

    void SetVolumeKeys(bool on)
    {
        if (_hwnd == IntPtr.Zero || on == _volumeKeys) return;
        _volumeKeys = on;
        foreach (var (id, key, mod) in new[] { (HotkeyMute, 0xADu, Native.MOD_NOREPEAT), (HotkeyDown, 0xAEu, 0u), (HotkeyUp, 0xAFu, 0u) })
            if (!on) Native.UnregisterHotKey(_hwnd, id);
            else if (!Native.RegisterHotKey(_hwnd, id, mod, key)) Log.Write("Eine Lautstärketaste ist bereits belegt", new InvalidOperationException());
    }

    void RefreshVolumeTile() { if (_faces.TryGetValue("volume", out var update)) update(); }
}
