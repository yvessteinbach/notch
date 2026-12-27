using Avalonia.Media.Imaging;

namespace Notch;

/// <summary>Playback as the interface sees it. Where it comes from is up to the platform.</summary>
internal abstract class MediaService
{
    public static readonly Avalonia.Media.Color DefaultAccent = Avalonia.Media.Color.FromRgb(0xF2, 0xF2, 0xF2);

    public event Action? Changed;
    public event Action? TrackChanged;

    protected void RaiseChanged() => Changed?.Invoke();

    protected void RaiseTrack() => TrackChanged?.Invoke();

    public bool HasMedia { get; internal set; }
    public bool IsPlaying { get; internal set; }
    public string Title { get; internal set; } = "";
    public string Artist { get; internal set; } = "";
    public Bitmap? Cover { get; internal set; }
    public Avalonia.Media.Color Accent { get; internal set; } = DefaultAccent;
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
        Accent = AccentOf(Cover);
    }

    protected void Clear()
    {
        HasMedia = IsPlaying = CanSeek = false;
        Title = Artist = "";
        Cover = null;
        Accent = DefaultAccent;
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

    /// <summary>The most vivid colour of the cover, bright enough for a black background.</summary>
    internal static Avalonia.Media.Color AccentOf(Bitmap img)
    {
        using var small = img.CreateScaledBitmap(new(16, 16), BitmapInterpolationMode.MediumQuality);
        var px = Pixels.Of(small);
        double r = 0,
            g = 0,
            b = 0,
            sum = 0;
        for (var i = 0; i < px.Length; i += 4)
        {
            double max = Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])),
                min = Math.Min(px[i], Math.Min(px[i + 1], px[i + 2]));
            var weight = Math.Pow((max - min) / 255, 2) + 0.0005;
            b += px[i] * weight;
            g += px[i + 1] * weight;
            r += px[i + 2] * weight;
            sum += weight;
        }
        r /= sum;
        g /= sum;
        b /= sum;
        var peak = Math.Max(r, Math.Max(g, b));
        if (peak < 1)
            return DefaultAccent;
        var k = 235 / peak;
        // Mix in some white so dark blue stays readable.
        byte Mix(double c) => (byte)Math.Clamp(c * k * 0.8 + 255 * 0.2, 0, 255);
        return Avalonia.Media.Color.FromRgb(Mix(r), Mix(g), Mix(b));
    }
}
