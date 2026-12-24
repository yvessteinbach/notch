using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Notch;

/// <summary>Kurze Anzeigen für das System: Lautstärke, Helligkeit, Akku, Feststelltaste und Audiogerät.</summary>
internal sealed partial class NotchWindow
{
    const double HudBar = 142;

    /// <summary>Mit <see cref="Level"/> ein Balken, sonst Text links und Wert rechts.</summary>
    internal sealed record Hud(string Icon, string Text, string Value, double? Level = null, IBrush? Accent = null, bool Dim = false);

    internal readonly Volume Volume = System_.Volume;
    readonly DispatcherTimer _hudEnd = new();
    Hud? _hud;
    bool? _caps, _plugged;
    int? _brightness;
    int _charge;
    long _powerChanged;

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
        HudOpen.IsVisible = on;
        Conceal(Status, on || _editing && _tab == 0);
        if (!on || _hud is not { } h) return;
        HudIcon.Code = h.Icon; HudIcon.Foreground = h.Accent ?? Res(h.Dim ? "Muted" : "Ink");
        HudText.Text = h.Text; HudText.IsVisible = h.Level == null;
        HudTrack.IsVisible = h.Level != null;
        HudFill.Background = Res(h.Dim ? "Faint" : "Ink");
        HudValue.Text = h.Value; HudValue.Foreground = Res(h.Dim ? "Muted" : "Ink");
        HudValue.IsVisible = !(h.Value == "");
        if (h.Level is { } level) Slide(HudFill, level * HudTrack.Width);
    }

    /// <summary>Anzeige in der eingeklappten Notch. Gibt die nötige Breite zurück.</summary>
    double LayoutHud(Hud h)
    {
        LiveIcon.Code = h.Icon; LiveIcon.Foreground = h.Accent ?? Res(h.Dim ? "Muted" : "Ink"); LiveIcon.IsVisible = true;
        LiveTime.Text = h.Value; LiveTime.Foreground = Res(h.Dim ? "Muted" : "Ink"); LiveTime.IsVisible = true;
        if (h.Level is { } level)
        {
            LiveBar.IsVisible = true;
            LiveBarFill.Background = Res(h.Dim ? "Faint" : "Ink");
            Slide(LiveBarFill, level * HudBar);
            return 42 + HudBar + 50;
        }
        LiveText.Text = h.Text; LiveText.IsVisible = true;
        LiveTime.Measure(new(double.PositiveInfinity, LiveHeight));
        var right = h.Value == "" ? 18 : LiveTime.DesiredSize.Width + 18;
        LiveText.Margin = new(42, 0, right, 1);
        LiveText.Measure(new(double.PositiveInfinity, LiveHeight));
        return Math.Clamp(Math.Ceiling(LiveText.DesiredSize.Width) + 2, 120, 460);
    }

    void Slide(Control fill, double to)
    {
        var from = double.IsNaN(fill.Width) ? 0 : fill.Width;
        Anim.Run(this, fill, "width", from, to, 110, v => fill.Width = Math.Max(0, v));
    }

    // ---------- Beobachten ----------

    /// <summary>Alle 50 ms. Der erste Durchgang merkt sich nur den Stand.</summary>
    void SampleSystem()
    {
        var change = Volume.Sample();
        if (change != Volume.Change.None) RefreshVolumeTile();
        if (change == Volume.Change.Device) { UpdateVolumeKeys(); ShowHud(new((Volume.Device.Contains("Lautsprecher") || Volume.Device.Contains("Speaker")) ? "\uE7F5" : "\uE7F6", Volume.Device, Percent(Volume.Percent))); }
        else if (change == Volume.Change.Level) ShowVolume();

        var caps = System_.CapsLock;
        if (_caps is { } was && was != caps) ShowHud(new(caps ? "\uE72E" : "\uE785", T("Feststelltaste"), caps ? T("Ein") : T("Aus"), Dim: !caps));
        _caps = caps;
        if (_ticks % 10 == 0) SamplePower();
    }

    void SamplePower()
    {
        var p = System_.Power;
        if (!p.Battery) return;
        var (plugged, charge) = (p.Plugged, (int)Math.Round(p.Level * 100));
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
        if (first || Environment.TickCount64 - _powerChanged < 2500 || System_.Power is { Battery: true } p && p.Plugged != (_plugged ?? true)) return;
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

    /// <summary>Im Vollbild ist die Notch weg, dann gehören die Tasten wieder dem System.</summary>
    internal void UpdateVolumeKeys() { if (_shown) System_.GrabVolumeKeys(_settings.ShowHuds && !_hidden && Volume.Available); }

    void RefreshVolumeTile() { if (_faces.TryGetValue("volume", out var update)) update(); }
}
