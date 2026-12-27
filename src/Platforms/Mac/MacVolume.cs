namespace Notch;

internal sealed class MacVolume : Volume
{
    uint _device;
    bool _known;

    public override bool Available => _device != 0;

    public override Change Sample()
    {
        var device = Mac.Speaker();
        // Some outputs, HDMI for example, have no volume control of their own.
        if (device == 0 || !Mac.Get<float>(device, Mac.MainVolume, out var level))
        {
            _device = 0;
            return Change.None;
        }
        var muted = Mac.Get<uint>(device, Mac.Mute, out var m) && m != 0;
        var percent = (int)Math.Round(level * 100);
        var change =
            device != _device ? Change.Device
            : percent != Percent || muted != Muted ? Change.Level
            : Change.None;
        if (device != _device)
            Device = Mac.NameOf(device) is { Length: > 0 } n ? n : T("Speakers");
        (_device, Percent, Muted) = (device, percent, muted);
        if (_known)
            return change;
        _known = true;
        return Change.Device;
    }

    /// <summary>Sixteen steps, like the keys of macOS.</summary>
    internal static float NextStep(int percent, int direction)
    {
        var step = percent * 0.16;
        // The tolerance absorbs that the percentage is rounded.
        return (float)Math.Clamp(direction > 0 ? Math.Floor(step + 0.1) + 1 : Math.Ceiling(step - 0.1) - 1, 0, 16) / 16;
    }

    public override void Step(int direction)
    {
        if (!Available)
            return;
        Mac.Put(_device, Mac.MainVolume, NextStep(Percent, direction));
        if (direction > 0 && Muted)
            Mac.Put(_device, Mac.Mute, 0u);
    }

    public override void ToggleMute()
    {
        if (Available)
            Mac.Put(_device, Mac.Mute, Muted ? 0u : 1u);
    }
}
