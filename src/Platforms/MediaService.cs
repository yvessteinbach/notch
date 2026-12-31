using Avalonia.Media.Imaging;

namespace Notch;

/// <summary>Playback as the interface sees it. Where it comes from is up to the platform.</summary>
internal abstract class MediaService
{
    public event Action? Changed;
    public event Action? TrackChanged;

    protected void RaiseChanged() => Changed?.Invoke();

    protected void RaiseTrack() => TrackChanged?.Invoke();

    public bool HasMedia { get; internal set; }
    public bool IsPlaying { get; internal set; }
    public string Title { get; internal set; } = "";
    public string Artist { get; internal set; } = "";
    public Bitmap? Cover { get; internal set; }
    public TimeSpan Duration { get; internal set; }
    public bool CanSeek { get; internal set; }

    TimeSpan _position;
    DateTimeOffset _positionAt = DateTimeOffset.UtcNow;

    public TimeSpan Position
    {
        get
        {
            var p = IsPlaying ? _position + (DateTimeOffset.UtcNow - _positionAt) : _position;
            return p < TimeSpan.Zero ? TimeSpan.Zero
                : Duration > TimeSpan.Zero && p > Duration ? Duration
                : p;
        }
        internal set => SetPosition(value, DateTimeOffset.UtcNow);
    }

    protected void SetPosition(TimeSpan value, DateTimeOffset at) => (_position, _positionAt) = (value, at);

    protected void SetCover(Stream image)
    {
        Cover = Bitmap.DecodeToHeight(image, 260);
    }

    protected void Clear()
    {
        HasMedia = IsPlaying = CanSeek = false;
        Title = Artist = "";
        Cover = null;
        Duration = TimeSpan.Zero;
    }

    public abstract Task StartAsync();
    public abstract void PlayPause();
    public abstract void Next();
    public abstract void Previous();

    public void Seek(TimeSpan to)
    {
        Position = to;
        SeekCore(to);
    }

    protected abstract void SeekCore(TimeSpan to);
}
