using System.Runtime.InteropServices;

namespace Notch;

/// <summary>Lautstärke des Standard-Lautsprechers. Folgt, wenn Windows auf ein anderes Gerät wechselt.</summary>
internal sealed class Volume
{
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr n);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr n);
        [PreserveSig] int GetChannelCount(out int n);
        [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float db);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(int channel, float db, ref Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(int channel, float level, ref Guid context);
        [PreserveSig] int GetChannelVolumeLevel(int channel, out float db);
        [PreserveSig] int GetChannelVolumeLevelScalar(int channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref AudioMeter.PropVariant v);

    public enum Change { None, Level, Device }

    IAudioEndpointVolume? _control;
    string _id = "";
    DateTime _nextLookup;

    public bool Available => _control != null;
    public int Percent { get; private set; }
    public bool Muted { get; private set; }
    public string Device { get; private set; } = "";

    /// <summary>Liest den aktuellen Stand und sagt, was sich seit dem letzten Mal geändert hat.</summary>
    public Change Sample()
    {
        try
        {
            var switched = DateTime.UtcNow > _nextLookup && Lookup();
            var (percent, muted) = (Percent, Muted);
            if (!Read()) return Change.None;
            return switched ? Change.Device : percent != Percent || muted != Muted ? Change.Level : Change.None;
        }
        catch (Exception e) when (e is COMException or InvalidCastException) { _control = null; return Change.None; }
    }

    bool Read()
    {
        if (_control == null) return false;
        if (_control.GetMasterVolumeLevelScalar(out var level) != 0 || _control.GetMute(out var mute) != 0) { _control = null; _id = ""; return false; }
        (Percent, Muted) = ((int)Math.Round(level * 100), mute);
        return true;
    }

    /// <summary>Wahr, wenn jetzt ein anderes Gerät spielt als vorher.</summary>
    bool Lookup()
    {
        _nextLookup = DateTime.UtcNow.AddSeconds(1.5);
        var all = (AudioMeter.IMMDeviceEnumerator)new AudioMeter.MMDeviceEnumerator();
        if (all.GetDefaultAudioEndpoint(0, 1, out var device) != 0 || device.GetId(out var id) != 0) { _control = null; _id = ""; return false; }
        if (id == _id && _control != null) return false;
        var iid = typeof(IAudioEndpointVolume).GUID;
        if (device.Activate(ref iid, 23, IntPtr.Zero, out var o) != 0) return false;
        _control = (IAudioEndpointVolume)o;
        _id = id;
        Device = NameOf(device);
        return true;
    }

    static string NameOf(AudioMeter.IMMDevice device)
    {
        if (device.OpenPropertyStore(0, out var store) != 0) return T("Lautsprecher");
        // Eingebaute heissen nach dem Chip, da sagt die Art («Lautsprecher», «Kopfhörer») mehr. Sonst zählt der Gerätename.
        var kind = Read(new("a45c254e-df1c-4efd-8020-67d146a850e0"), 2);
        var name = Read(new("026e516e-b814-414b-83cd-856d6fef4822"), 2);
        return Friendly(kind, name);

        string Read(Guid set, int id)
        {
            var key = new AudioMeter.PropertyKey { Set = set, Id = id };
            if (store.GetValue(ref key, out var v) != 0) return "";
            var s = v.Type == 31 ? Marshal.PtrToStringUni(v.Value) ?? "" : "";
            PropVariantClear(ref v);
            return s;
        }
    }

    internal static string Friendly(string kind, string name)
    {
        var builtIn = new[] { "Realtek", "High Definition", "Smart Sound", "Conexant", "Cirrus" }.Any(x => name.Contains(x, StringComparison.OrdinalIgnoreCase));
        return name != "" && !builtIn ? name : kind != "" ? kind : T("Lautsprecher");
    }

    /// <summary>Wie die Tasten von Windows: in Zweierschritten, lauter hebt die Stummschaltung auf.</summary>
    internal static int Next(int percent, int direction) => Math.Clamp((direction > 0 ? percent / 2 + 1 : (percent + 1) / 2 - 1) * 2, 0, 100);

    public void Step(int direction)
    {
        var context = Guid.Empty;
        Use(c => { c.SetMasterVolumeLevelScalar(Next(Percent, direction) / 100f, ref context); if (direction > 0 && Muted) c.SetMute(false, ref context); });
    }

    public void ToggleMute()
    {
        var context = Guid.Empty;
        Use(c => c.SetMute(!Muted, ref context));
    }

    void Use(Action<IAudioEndpointVolume> action)
    {
        try { if (Read()) { action(_control!); Read(); } }
        catch (Exception e) when (e is COMException or InvalidCastException) { _control = null; }
    }
}
