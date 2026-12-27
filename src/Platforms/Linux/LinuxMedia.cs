using Avalonia.Threading;
using Tmds.DBus.Protocol;

namespace Notch;

/// <summary>MPRIS is how Spotify, browsers and almost every player on Linux announce themselves.</summary>
internal sealed class LinuxMedia : MediaService
{
    const string Prefix = "org.mpris.MediaPlayer2.",
        Object = "/org/mpris/MediaPlayer2",
        Interface = "org.mpris.MediaPlayer2.Player";
    readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(1) };
    DBusConnection? _bus;
    string _player = "",
        _track = "",
        _id = "";
    bool _busy;

    public override async Task StartAsync()
    {
        try
        {
            if (DBusAddress.Session is not { } address)
                return;
            _bus = new(address);
            await _bus.ConnectAsync();
        }
        catch (Exception e)
        {
            Log.Write("D-Bus", e);
            _bus = null;
            return;
        }
        _poll.Tick += async (_, _) =>
        {
            if (_busy)
                return;
            _busy = true;
            try
            {
                await Poll();
            }
            catch (Exception e)
            {
                Log.Write("Reading playback", e);
                _poll.Interval = TimeSpan.FromSeconds(10);
            }
            _busy = false;
        };
        _poll.Start();
    }

    async Task Poll()
    {
        (string Name, Dictionary<string, VariantValue> P)? best = null;
        foreach (var name in (await _bus!.ListServicesAsync()).Where(n => n.StartsWith(Prefix)).OrderBy(n => n != _player))
        {
            Dictionary<string, VariantValue> p;
            try
            {
                p = await _bus.CallMethodAsync(
                    All(name),
                    static (Message m, object? _) => m.GetBodyReader().ReadDictionaryOfStringToVariantValue(),
                    null
                );
            }
            catch (DBusErrorReplyException)
            {
                continue;
            } // The player has just quit.
            if (Text(p, "PlaybackStatus") == "Playing")
            {
                best = (name, p);
                break;
            }
            if (best == null && Text(p, "PlaybackStatus") == "Paused")
                best = (name, p);
        }
        if (best is not { } b)
        {
            if (HasMedia)
            {
                Clear();
                _track = "";
                RaiseChanged();
            }
            return;
        }

        var data =
            b.P.TryGetValue("Metadata", out var raw) && raw.Type == VariantValueType.Dictionary
                ? raw.GetDictionary<string, VariantValue>()
                : [];
        var (title, artist, playing) = (Text(data, "xesam:title"), Text(data, "xesam:artist"), Text(b.P, "PlaybackStatus") == "Playing");
        var (length, position) = (Micro(data, "mpris:length"), Micro(b.P, "Position"));
        var track = $"{b.Name}|{title}|{artist}";
        var (changed, first) = (track != _track, _track == "");
        if (!changed && playing == IsPlaying && length == Duration && Math.Abs((position - Position).TotalSeconds) < 1.5)
            return;
        (_player, _track, _id) = (b.Name, track, Text(data, "mpris:trackid"));
        (HasMedia, IsPlaying, Title, Artist, Duration) = (true, playing, title, artist, length);
        CanSeek =
            _id != ""
            && length > TimeSpan.Zero
            && b.P.TryGetValue("CanSeek", out var seek)
            && seek.Type == VariantValueType.Bool
            && seek.GetBool();
        SetPosition(position, DateTimeOffset.UtcNow);
        if (changed)
            (Cover, Accent) = (null, DefaultAccent);
        RaiseChanged();
        if (!changed)
            return;
        if (!first && playing)
            RaiseTrack();
        using var picture = await Tool.Picture(Text(data, "mpris:artUrl"));
        if (picture == null || track != _track)
            return;
        SetCover(picture);
        RaiseChanged();
    }

    static string Text(Dictionary<string, VariantValue> d, string key) =>
        !d.TryGetValue(key, out var v)
            ? ""
            : v.Type switch
            {
                VariantValueType.String => v.GetString(),
                VariantValueType.ObjectPath => v.GetObjectPathAsString(),
                VariantValueType.Array when v.Count > 0 && v.GetItem(0).Type == VariantValueType.String => string.Join(
                    ", ",
                    Enumerable.Range(0, v.Count).Select(i => v.GetItem(i).GetString())
                ),
                _ => "",
            };

    /// <summary>Some players are not strict about the number type.</summary>
    static TimeSpan Micro(Dictionary<string, VariantValue> d, string key) =>
        !d.TryGetValue(key, out var v)
            ? TimeSpan.Zero
            : TimeSpan.FromMicroseconds(
                v.Type switch
                {
                    VariantValueType.Int64 => v.GetInt64(),
                    VariantValueType.UInt64 => v.GetUInt64(),
                    VariantValueType.Int32 => v.GetInt32(),
                    VariantValueType.UInt32 => v.GetUInt32(),
                    VariantValueType.Double => v.GetDouble(),
                    _ => 0,
                }
            );

    MessageBuffer All(string player)
    {
        using var w = _bus!.GetMessageWriter();
        w.WriteMethodCallHeader(player, Object, "org.freedesktop.DBus.Properties", "GetAll", "s", MessageFlags.None);
        w.WriteString(Interface);
        return w.CreateMessage();
    }

    async void Call(string method, TimeSpan? to = null)
    {
        if (_bus == null || _player == "")
            return;
        try
        {
            await _bus.CallMethodAsync(Message());
        }
        catch (Exception e)
        {
            Log.Write("Controlling the player", e);
        }

        MessageBuffer Message()
        {
            using var w = _bus.GetMessageWriter();
            w.WriteMethodCallHeader(_player, Object, Interface, method, to == null ? null : "ox", MessageFlags.None);
            if (to is { } t)
            {
                w.WriteObjectPath(_id);
                w.WriteInt64((long)t.TotalMicroseconds);
            }
            return w.CreateMessage();
        }
    }

    public override void PlayPause() => Call("PlayPause");

    public override void Next() => Call("Next");

    public override void Previous() => Call("Previous");

    protected override void SeekCore(TimeSpan to)
    {
        if (_id != "")
            Call("SetPosition", to);
    }
}
