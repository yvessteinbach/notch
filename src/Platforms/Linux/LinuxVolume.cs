using System.Text.RegularExpressions;

namespace Notch;

/// <summary><c>pactl</c> ships with PulseAudio and PipeWire. It reports changes itself and is only queried then.</summary>
internal sealed class LinuxVolume : Volume
{
    internal readonly record struct State(int Percent, bool Muted, string Sink, string Name);

    State? _now,
        _shown;
    bool _started,
        _asked,
        _busy,
        _again;

    /// <summary>Until the first answer, sound counts as available if <c>pactl</c> exists.</summary>
    public override bool Available => _now != null || !_asked && File.Exists("/usr/bin/pactl");

    public override Change Sample()
    {
        if (!_started)
        {
            _started = true;
            Tool.Follow(
                "pactl",
                ["subscribe"],
                line =>
                {
                    if (line.Contains("on sink #") || line.Contains("on server"))
                        Refresh();
                }
            );
            Refresh();
        }
        if (_now is not { } now || now == _shown)
            return Change.None;
        // The first reading is not a change worth showing.
        var change =
            _shown is not { } shown ? Change.None
            : now.Sink != shown.Sink ? Change.Device
            : Change.Level;
        (_shown, Percent, Muted, Device) = (now, now.Percent, now.Muted, now.Name);
        return change;
    }

    async void Refresh()
    {
        if (_busy)
        {
            _again = true;
            return;
        }
        _busy = true;
        do
        {
            _again = false;
            _now = Parse((await Tool.Output("pactl", "get-default-sink")).Trim(), await Tool.Output("pactl", "list", "sinks"));
        } while (_again);
        _busy = false;
        _asked = true;
    }

    internal static State? Parse(string sink, string list)
    {
        if (sink == "")
            return null;
        foreach (var block in Regex.Split(list, @"^Sink #", RegexOptions.Multiline))
        {
            if (Get(@"^\s*Name: (.+)$") != sink || Get(@"^\s*Volume:.*?(\d+)%") is not { } percent)
                continue;
            return new(int.Parse(percent), Get(@"^\s*Mute: (\w+)") == "yes", sink, Get(@"^\s*Description: (.+)$") ?? sink);
            string? Get(string pattern) =>
                Regex.Match(block, pattern, RegexOptions.Multiline) is { Success: true } m ? m.Groups[1].Value.Trim() : null;
        }
        return null;
    }

    public override void Step(int direction)
    {
        if (!Available)
            return;
        Tool.Start("pactl", ["set-sink-volume", "@DEFAULT_SINK@", Next(Math.Min(100, Percent), direction) + "%"]);
        if (direction > 0 && Muted)
            Tool.Start("pactl", ["set-sink-mute", "@DEFAULT_SINK@", "0"]);
    }

    public override void ToggleMute()
    {
        if (Available)
            Tool.Start("pactl", ["set-sink-mute", "@DEFAULT_SINK@", "toggle"]);
    }
}
