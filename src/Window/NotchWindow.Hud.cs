using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Notch;

/// <summary>Brief system displays: volume, brightness, battery, Caps Lock and audio device.</summary>
internal sealed partial class NotchWindow
{
    const double HudBar = 142;

    /// <summary>With <see cref="Level"/> a bar, otherwise text on the left and a value on the right.</summary>
    internal sealed record Hud(string Icon, string Text, string Value, double? Level = null, IBrush? Accent = null, bool Dim = false);

    internal readonly Volume Volume = Os.Volume;
    readonly DispatcherTimer _hudEnd = new();
    Hud? _hud;
    bool _keysFit;
    bool? _caps,
        _plugged;
    int? _brightness;
    int _charge;
    long _powerChanged;

    void InitHud()
    {
        _hudEnd.Tick += (_, _) =>
        {
            _hudEnd.Stop();
            _hud = null;
            ShowOpenHud();
            UpdateNotch();
        };
        Volume.Sample();
    }

    internal void ShowHud(Hud hud)
    {
        if (!_settings.ShowHuds || _hidden)
            return;
        _hud = hud;
        _hudEnd.Stop();
        _hudEnd.Interval = TimeSpan.FromSeconds(hud.Level != null ? 1.6 : 2.6);
        _hudEnd.Start();
        ShowOpenHud();
        UpdateNotch();
    }

    /// <summary>While Notch is open, the display replaces battery and clock at the top right.</summary>
    void ShowOpenHud()
    {
        var on = _open && _hud != null && !(_editing && _page == Page.Home);
        HudOpen.IsVisible = on;
        Conceal(Status, on || _editing && _page == Page.Home);
        if (!on || _hud is not { } h)
            return;
        HudIcon.Code = h.Icon;
        HudIcon.Foreground = h.Accent ?? Res(h.Dim ? "Muted" : "Ink");
        HudText.Text = h.Text;
        HudText.IsVisible = h.Level == null;
        HudTrack.IsVisible = h.Level != null;
        HudFill.Background = Res(h.Dim ? "Faint" : "Brand");
        HudValue.Text = h.Value;
        HudValue.Foreground = Res(h.Dim ? "Muted" : "Ink");
        HudValue.IsVisible = !(h.Value == "");
        if (h.Level is { } level)
            Slide(HudFill, level * HudTrack.Width);
    }

    /// <summary>Display in the collapsed notch. Returns the width it needs.</summary>
    double LayoutHud(Hud h)
    {
        LiveIcon.Code = h.Icon;
        LiveIcon.Foreground = h.Accent ?? Res(h.Dim ? "Muted" : "Ink");
        LiveIcon.IsVisible = true;
        LiveTime.Text = h.Value;
        LiveTime.Foreground = Res(h.Dim ? "Muted" : "Ink");
        LiveTime.IsVisible = true;
        if (h.Level is { } level)
        {
            LiveBar.IsVisible = true;
            LiveBarFill.Background = Res(h.Dim ? "Faint" : "Brand");
            Slide(LiveBarFill, level * HudBar);
            return 42 + HudBar + 50;
        }
        LiveText.Text = h.Text;
        LiveText.IsVisible = true;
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

    // ---------- Sampling ----------

    /// <summary>Every 50 ms. The first pass only records the state.</summary>
    void SampleSystem()
    {
        var change = Volume.Sample();
        if (change != Volume.Change.None)
            RefreshVolumeTile();
        // Without an adjustable device, HDMI for example, the keys go back to the system.
        if (Volume.Available != _keysFit)
            UpdateVolumeKeys();
        if (change == Volume.Change.Device)
            ShowHud(
                new(
                    (Volume.Device.Contains("Lautsprecher") || Volume.Device.Contains("Speaker")) ? "\uE7F5" : "\uE7F6",
                    Volume.Device,
                    Percent(Volume.Percent)
                )
            );
        else if (change == Volume.Change.Level)
            ShowVolume();

        var caps = Os.CapsLock;
        if (_caps is { } was && was != caps)
            ShowHud(new(caps ? "\uE72E" : "\uE785", T("Caps Lock"), caps ? T("On") : T("Off"), Dim: !caps));
        _caps = caps;
        if (_ticks % 10 == 0)
            SamplePower();
    }

    void SamplePower()
    {
        var p = Os.Power;
        if (!p.Battery)
            return;
        var (plugged, charge) = (p.Plugged, (int)Math.Round(p.Level * 100));
        if (_plugged is { } was)
        {
            if (was != plugged)
                _powerChanged = Environment.TickCount64;
            if (PowerHud(was, plugged, _charge, charge) is { } hud)
                ShowHud(hud);
        }
        (_plugged, _charge) = (plugged, charge);
    }

    /// <summary>What the change from one battery state to the next is worth reporting, or null.</summary>
    internal static Hud? PowerHud(bool wasPlugged, bool plugged, int before, int now)
    {
        if (!wasPlugged && plugged)
            return new("\uE945", now >= 100 ? T("Plugged in") : T("Charging"), Percent(now), Accent: Green);
        if (wasPlugged && !plugged)
            return new(BatteryGlyph(now), T("On battery|short"), Percent(now));
        if (plugged)
            return before < 100 && now >= 100 ? new("\uE945", T("Fully charged"), Percent(100), Accent: Green) : null;
        return new[] { 20, 10, 5 }.Any(x => before > x && now <= x)
            ? new(BatteryGlyph(now), T("Battery low"), Percent(now), Accent: Red)
            : null;
    }

    static string BatteryGlyph(int percent) => percent >= 95 ? "\uE83F" : ((char)(0xE850 + percent / 10)).ToString();

    void OnBrightness(int percent)
    {
        var first = _brightness == null;
        if (_brightness == percent)
            return;
        _brightness = percent;
        // Windows changes the brightness itself when plugging in or out. The battery message wins then.
        if (first || Environment.TickCount64 - _powerChanged < 2500 || Os.Power is { Battery: true } p && p.Plugged != (_plugged ?? true))
            return;
        ShowHud(new("\uE706", T("Brightness"), percent.ToString(), percent / 100.0));
    }

    // ---------- Volume ----------

    internal static Hud VolumeHud(int percent, bool muted) =>
        new(VolumeGlyph(percent, muted), T("Volume"), percent.ToString(), percent / 100.0, Dim: muted);

    static string VolumeGlyph(int percent, bool muted) =>
        muted ? "\uE74F"
        : percent == 0 ? "\uE992"
        : percent < 34 ? "\uE993"
        : percent < 67 ? "\uE994"
        : "\uE995";

    void ShowVolume()
    {
        // The widget already shows the same change.
        if (Os.SystemShowsVolume || _open && _page == Page.Home && _tiles.ContainsKey("volume"))
            return;
        ShowHud(VolumeHud(Volume.Percent, Volume.Muted));
    }

    void ChangeVolume(int direction)
    {
        if (direction == 0)
            Volume.ToggleMute();
        else
            Volume.Step(direction);
        RefreshVolumeTile();
        ShowVolume();
    }

    /// <summary>In full screen Notch is hidden, so the keys belong to the system again.</summary>
    internal void UpdateVolumeKeys()
    {
        if (!_shown)
            return;
        _keysFit = Volume.Available;
        Os.GrabVolumeKeys(_settings.ShowHuds && !_hidden && _keysFit);
    }

    void RefreshVolumeTile()
    {
        if (_faces.TryGetValue("volume", out var update))
            update();
    }
}
