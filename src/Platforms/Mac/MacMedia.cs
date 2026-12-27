using System.Text.Json;

namespace Notch;

/// <summary>
/// Spotify and Music. macOS has no official way to query other apps.
/// A script running alongside checks every second and only writes when something changes. It never launches an app.
/// </summary>
internal sealed class MacMedia : MediaService
{
    const string Script = """
        ObjC.import('Foundation');
        const out = $.NSFileHandle.fileHandleWithStandardOutput;
        const say = s => out.writeData($(s + '\n').dataUsingEncoding(4));
        let last = '', at = 0, pos = 0, beat = 0;
        while (true) {
          let best = null;
          for (const name of ['Spotify', 'Music']) {
            try {
              const app = Application(name);
              if (!app.running()) continue;
              const state = app.playerState();
              if (state !== 'playing' && state !== 'paused') continue;
              if (best && (best.playing || state !== 'playing')) continue;
              const t = app.currentTrack, spotify = name === 'Spotify';
              best = { app: name, playing: state === 'playing', title: t.name(), artist: t.artist(), length: spotify ? t.duration() / 1000 : t.duration(), position: app.playerPosition(), cover: spotify ? t.artworkUrl() : '' };
            } catch (e) { }
          }
          const now = Date.now() / 1000, key = best ? JSON.stringify([best.app, best.playing, best.title, best.artist, best.cover]) : '';
          const expected = pos + (best && best.playing ? now - at : 0);
          if (key !== last || best && Math.abs(best.position - expected) > 1.5) { say(best ? JSON.stringify(best) : '{}'); last = key; at = now; pos = best ? best.position : 0; }
          else if (++beat % 10 === 0) say('');
          delay(1);
        }
        """;

    string _app = "",
        _track = "";

    public override Task StartAsync()
    {
        Tool.Follow("/usr/bin/osascript", ["-l", "JavaScript", "-e", Script], Read);
        return Task.CompletedTask;
    }

    async void Read(string line)
    {
        try
        {
            using var json = JsonDocument.Parse(line);
            var r = json.RootElement;
            if (!r.TryGetProperty("app", out var app))
            {
                Clear();
                _track = "";
                RaiseChanged();
                return;
            }
            _app = app.GetString()!;
            (HasMedia, CanSeek, IsPlaying) = (true, true, r.GetProperty("playing").GetBoolean());
            (Title, Artist) = (r.GetProperty("title").GetString() ?? "", r.GetProperty("artist").GetString() ?? "");
            Duration = TimeSpan.FromSeconds(r.GetProperty("length").GetDouble());
            SetPosition(TimeSpan.FromSeconds(r.GetProperty("position").GetDouble()), DateTimeOffset.UtcNow);
            var track = $"{_app}|{Title}|{Artist}";
            var changed = track != _track;
            var first = _track == "";
            _track = track;
            if (changed)
                (Cover, Accent) = (null, DefaultAccent);
            RaiseChanged();
            if (!changed)
                return;
            if (!first && IsPlaying)
                RaiseTrack();
            var address = r.GetProperty("cover").GetString();
            using var picture = _app == "Spotify" ? await Tool.Picture(address ?? "") : await FromMusic();
            if (picture == null || track != _track)
                return;
            SetCover(picture);
            RaiseChanged();
        }
        catch (Exception e)
        {
            Log.Write("Reading playback", e);
        }
    }

    /// <summary>AppleScript returns the cover as <c>data tdtaFFD8…</c>.</summary>
    static async Task<Stream?> FromMusic()
    {
        var text = await Tool.Output(
            "/usr/bin/osascript",
            "-e",
            "tell application \"Music\" to get raw data of artwork 1 of current track"
        );
        var start = text.IndexOf("data ", StringComparison.Ordinal);
        if (start < 0)
            return null;
        var hex = new string(text[(start + 9)..].TakeWhile(Uri.IsHexDigit).ToArray());
        return hex.Length < 100 ? null : new MemoryStream(Convert.FromHexString(hex[..(hex.Length & ~1)]));
    }

    void Tell(string what)
    {
        if (_app != "")
            Tool.Start("/usr/bin/osascript", ["-e", $"tell application \"{_app}\" to {what}"]);
    }

    public override void PlayPause() => Tell("playpause");

    public override void Next() => Tell("next track");

    public override void Previous() => Tell("previous track");

    protected override void SeekCore(TimeSpan to) => Tell(FormattableString.Invariant($"set player position to {to.TotalSeconds:0.0}"));
}
