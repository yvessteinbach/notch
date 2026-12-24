using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;

namespace Notch;

/// <summary>Aktuelle Wiedergabe über die Windows-Mediensteuerung (Spotify, Browser, VLC …).</summary>
public sealed class MediaService(Dispatcher ui)
{
    public static readonly Color DefaultAccent = Color.FromRgb(0xF2, 0xF2, 0xF2);

    public event Action? Changed;
    public event Action? TrackChanged;

    public bool HasMedia { get; internal set; }
    public bool IsPlaying { get; internal set; }
    public string Title { get; internal set; } = "";
    public string Artist { get; internal set; } = "";
    public ImageSource? Cover { get; internal set; }
    public Color Accent { get; internal set; } = DefaultAccent;
    public TimeSpan Duration { get; internal set; }
    public bool CanSeek { get; internal set; }

    TimeSpan _position;
    DateTimeOffset _positionAt = DateTimeOffset.UtcNow;
    Manager? _manager;
    Session? _session;
    int _version;

    public TimeSpan Position
    {
        get
        {
            var p = IsPlaying ? _position + (DateTimeOffset.UtcNow - _positionAt) : _position;
            return p < TimeSpan.Zero ? TimeSpan.Zero : Duration > TimeSpan.Zero && p > Duration ? Duration : p;
        }
        internal set { _position = value; _positionAt = DateTimeOffset.UtcNow; }
    }

    public async Task StartAsync()
    {
        try
        {
            _manager = await Manager.RequestAsync();
            _manager.CurrentSessionChanged += (_, _) => ui.InvokeAsync(Attach);
            Attach();
        }
        catch (Exception e) { Log.Write("Mediensteuerung nicht verfügbar", e); }
    }

    void Attach()
    {
        if (_session != null)
        {
            _session.MediaPropertiesChanged -= OnProps;
            _session.PlaybackInfoChanged -= OnPlayback;
            _session.TimelinePropertiesChanged -= OnTimeline;
        }
        _session = _manager?.GetCurrentSession();
        if (_session == null)
        {
            _version++;
            HasMedia = IsPlaying = false;
            Title = Artist = "";
            Cover = null;
            Changed?.Invoke();
            return;
        }
        _session.MediaPropertiesChanged += OnProps;
        _session.PlaybackInfoChanged += OnPlayback;
        _session.TimelinePropertiesChanged += OnTimeline;
        ReadPlayback();
        ReadTimeline();
        _ = ReadPropsAsync();
    }

    void OnProps(Session s, MediaPropertiesChangedEventArgs e) => ui.InvokeAsync(() => _ = ReadPropsAsync());
    void OnPlayback(Session s, PlaybackInfoChangedEventArgs e) => ui.InvokeAsync(() => { ReadPlayback(); ReadTimeline(); Changed?.Invoke(); });
    void OnTimeline(Session s, TimelinePropertiesChangedEventArgs e) => ui.InvokeAsync(() => { ReadTimeline(); Changed?.Invoke(); });

    void ReadPlayback()
    {
        try
        {
            var info = _session?.GetPlaybackInfo();
            IsPlaying = info?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            CanSeek = info?.Controls?.IsPlaybackPositionEnabled == true;
        }
        catch (Exception e) { Log.Write("Wiedergabestatus", e); }
    }

    void ReadTimeline()
    {
        try
        {
            var t = _session?.GetTimelineProperties();
            if (t == null) return;
            Duration = t.EndTime - t.StartTime;
            _position = t.Position - t.StartTime;
            // Manche Apps liefern keinen Zeitstempel (Jahr 1601).
            _positionAt = t.LastUpdatedTime.Year > 2000 ? t.LastUpdatedTime : DateTimeOffset.UtcNow;
        }
        catch (Exception e) { Log.Write("Zeitachse", e); }
    }

    async Task ReadPropsAsync()
    {
        var version = ++_version;
        var session = _session;
        if (session == null) return;
        try
        {
            var p = await session.TryGetMediaPropertiesAsync();
            if (version != _version || p == null) return;
            var isNew = p.Title != Title || p.Artist != Artist;
            Title = p.Title ?? "";
            Artist = p.Artist ?? "";
            HasMedia = Title.Length > 0;
            if (isNew) { Cover = null; Accent = DefaultAccent; }
            Changed?.Invoke();

            if (p.Thumbnail != null)
            {
                using var stream = await p.Thumbnail.OpenReadAsync();
                using var mem = new MemoryStream();
                await stream.AsStreamForRead().CopyToAsync(mem);
                if (version != _version) return;
                mem.Position = 0;
                var img = new BitmapImage();
                img.BeginInit();
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.DecodePixelHeight = 260;
                img.StreamSource = mem;
                img.EndInit();
                img.Freeze();
                Cover = img;
                Accent = AccentOf(img);
                Changed?.Invoke();
            }
            if (isNew && HasMedia && IsPlaying) TrackChanged?.Invoke();
        }
        catch (Exception e) { Log.Write("Titeldaten", e); }
    }

    /// <summary>Kräftigste Farbe des Covers, hell genug für schwarzen Grund.</summary>
    internal static Color AccentOf(BitmapSource img)
    {
        var small = new FormatConvertedBitmap(new TransformedBitmap(img, new ScaleTransform(16.0 / img.PixelWidth, 16.0 / img.PixelHeight)), PixelFormats.Bgr32, null, 0);
        int w = small.PixelWidth, h = small.PixelHeight;
        var px = new byte[w * h * 4];
        small.CopyPixels(px, w * 4, 0);
        double r = 0, g = 0, b = 0, sum = 0;
        for (var i = 0; i < px.Length; i += 4)
        {
            double max = Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])), min = Math.Min(px[i], Math.Min(px[i + 1], px[i + 2]));
            var weight = Math.Pow((max - min) / 255, 2) + 0.0005;
            b += px[i] * weight; g += px[i + 1] * weight; r += px[i + 2] * weight; sum += weight;
        }
        r /= sum; g /= sum; b /= sum;
        var peak = Math.Max(r, Math.Max(g, b));
        if (peak < 1) return DefaultAccent;
        var k = 235 / peak;
        // Etwas Weiss beimischen, damit dunkles Blau lesbar bleibt.
        byte Mix(double c) => (byte)Math.Clamp(c * k * 0.8 + 255 * 0.2, 0, 255);
        return Color.FromRgb(Mix(r), Mix(g), Mix(b));
    }

    public async void PlayPause() => await Try(s => s.TryTogglePlayPauseAsync().AsTask());
    public async void Next() => await Try(s => s.TrySkipNextAsync().AsTask());
    public async void Previous() => await Try(s => s.TrySkipPreviousAsync().AsTask());

    public async void Seek(TimeSpan to)
    {
        Position = to;
        await Try(s => s.TryChangePlaybackPositionAsync(to.Ticks).AsTask());
    }

    async Task Try(Func<Session, Task<bool>> action)
    {
        if (_session == null) return;
        try { await action(_session); }
        catch (Exception e) { Log.Write("Mediensteuerung", e); }
    }
}
