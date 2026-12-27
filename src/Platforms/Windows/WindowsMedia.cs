using Avalonia.Threading;
using Windows.Media.Control;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace Notch;

/// <summary>Current playback through the Windows media controls (Spotify, browsers, VLC and so on).</summary>
internal sealed class WindowsMedia : MediaService
{
    static Dispatcher ui => Dispatcher.UIThread;
    Manager? _manager;
    Session? _session;
    int _version;

    public override async Task StartAsync()
    {
        try
        {
            _manager = await Manager.RequestAsync();
            _manager.CurrentSessionChanged += (_, _) => ui.InvokeAsync(Attach);
            Attach();
        }
        catch (Exception e)
        {
            Log.Write("Media controls are not available", e);
        }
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
            Clear();
            RaiseChanged();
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

    void OnPlayback(Session s, PlaybackInfoChangedEventArgs e) =>
        ui.InvokeAsync(() =>
        {
            ReadPlayback();
            ReadTimeline();
            RaiseChanged();
        });

    void OnTimeline(Session s, TimelinePropertiesChangedEventArgs e) =>
        ui.InvokeAsync(() =>
        {
            ReadTimeline();
            RaiseChanged();
        });

    void ReadPlayback()
    {
        try
        {
            var info = _session?.GetPlaybackInfo();
            IsPlaying = info?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            CanSeek = info?.Controls?.IsPlaybackPositionEnabled == true;
        }
        catch (Exception e)
        {
            Log.Write("Reading playback state", e);
        }
    }

    void ReadTimeline()
    {
        try
        {
            var t = _session?.GetTimelineProperties();
            if (t == null)
                return;
            Duration = t.EndTime - t.StartTime;
            // Some apps provide no timestamp (year 1601).
            SetPosition(t.Position - t.StartTime, t.LastUpdatedTime.Year > 2000 ? t.LastUpdatedTime : DateTimeOffset.UtcNow);
        }
        catch (Exception e)
        {
            Log.Write("Reading the timeline", e);
        }
    }

    async Task ReadPropsAsync()
    {
        var version = ++_version;
        var session = _session;
        if (session == null)
            return;
        try
        {
            var p = await session.TryGetMediaPropertiesAsync();
            if (version != _version || p == null)
                return;
            var isNew = p.Title != Title || p.Artist != Artist;
            Title = p.Title ?? "";
            Artist = p.Artist ?? "";
            HasMedia = Title.Length > 0;
            if (isNew)
            {
                Cover = null;
                Accent = DefaultAccent;
            }
            RaiseChanged();

            if (p.Thumbnail != null)
            {
                using var stream = await p.Thumbnail.OpenReadAsync();
                using var mem = new MemoryStream();
                await stream.AsStreamForRead().CopyToAsync(mem);
                if (version != _version)
                    return;
                mem.Position = 0;
                SetCover(mem);
                RaiseChanged();
            }
            if (isNew && HasMedia && IsPlaying)
                RaiseTrack();
        }
        catch (Exception e)
        {
            Log.Write("Reading track details", e);
        }
    }

    public override async void PlayPause() => await Try(s => s.TryTogglePlayPauseAsync().AsTask());

    public override async void Next() => await Try(s => s.TrySkipNextAsync().AsTask());

    public override async void Previous() => await Try(s => s.TrySkipPreviousAsync().AsTask());

    protected override async void SeekCore(TimeSpan to) => await Try(s => s.TryChangePlaybackPositionAsync(to.Ticks).AsTask());

    async Task Try(Func<Session, Task<bool>> action)
    {
        if (_session == null)
            return;
        try
        {
            await action(_session);
        }
        catch (Exception e)
        {
            Log.Write("Media controls", e);
        }
    }
}
