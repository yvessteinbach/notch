using System.Runtime.InteropServices;

namespace Notch;

/// <summary>Takes the volume keys before macOS sees them, so its own display never appears. This needs permission under Accessibility.</summary>
internal static unsafe partial class Mac
{
    const string Services = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";

    [DllImport(Services)]
    [return: MarshalAs(UnmanagedType.I1)]
    static extern bool AXIsProcessTrustedWithOptions(IntPtr options);

    [DllImport(Graphics)]
    static extern IntPtr CGEventTapCreate(
        uint tap,
        uint place,
        uint options,
        ulong events,
        delegate* unmanaged<IntPtr, uint, IntPtr, IntPtr, IntPtr> callback,
        IntPtr data
    );

    [DllImport(Graphics)]
    static extern void CGEventTapEnable(IntPtr tap, [MarshalAs(UnmanagedType.I1)] bool on);

    [DllImport(Foundation)]
    static extern IntPtr CFMachPortCreateRunLoopSource(IntPtr allocator, IntPtr port, nint order);

    [DllImport(Foundation)]
    static extern IntPtr CFRunLoopGetMain();

    [DllImport(Foundation)]
    static extern void CFRunLoopAddSource(IntPtr loop, IntPtr source, IntPtr mode);

    const uint SystemDefined = 14,
        TapTimedOut = 0xFFFFFFFE,
        TapStopped = 0xFFFFFFFF;

    static IntPtr _tap;
    static Func<Hotkey?, bool>? _volumeKey;

    /// <summary>With <paramref name="ask"/>, macOS shows its dialog if the permission is missing.</summary>
    public static bool MayCatchKeys(bool ask)
    {
        if (!ask)
            return AXIsProcessTrustedWithOptions(IntPtr.Zero);
        return Pool(() =>
        {
            var key = Text("AXTrustedCheckOptionPrompt");
            var yes = Send(Class("NSNumber"), "numberWithBool:", 1);
            var trusted = AXIsProcessTrustedWithOptions(Send(Class("NSDictionary"), "dictionaryWithObject:forKey:", yes, key));
            CFRelease(key);
            return trusted;
        });
    }

    /// <summary>Calls <paramref name="pressed"/> on the main thread, with null for releases and repeats. If it returns false, macOS gets the key.</summary>
    public static bool CatchVolumeKeys(Func<Hotkey?, bool> pressed)
    {
        _volumeKey = pressed;
        if (_tap != IntPtr.Zero)
            return true;
        _tap = CGEventTapCreate(1, 0, 0, 1UL << (int)SystemDefined, &Tapped, IntPtr.Zero);
        if (_tap == IntPtr.Zero)
            return false;
        var source = CFMachPortCreateRunLoopSource(IntPtr.Zero, _tap, 0);
        var mode = Text("kCFRunLoopCommonModes");
        CFRunLoopAddSource(CFRunLoopGetMain(), source, mode);
        CFRelease(mode);
        CFRelease(source);
        return true;
    }

    public static void EnableVolumeKeys(bool on)
    {
        if (_tap != IntPtr.Zero)
            CGEventTapEnable(_tap, on);
    }

    [UnmanagedCallersOnly]
    static IntPtr Tapped(IntPtr proxy, uint type, IntPtr e, IntPtr data)
    {
        try
        {
            if (type is TapTimedOut or TapStopped)
            {
                // macOS switches a tap off if it once answered too slowly.
                if (type == TapTimedOut)
                    CGEventTapEnable(_tap, true);
                return e;
            }
            if (type != SystemDefined)
                return e;
            var (subtype, value, flags) = Pool(() =>
            {
                var key = Send(Class("NSEvent"), "eventWithCGEvent:", e);
                return key == IntPtr.Zero
                    ? default
                    : ((short)Send(key, "subtype"), (long)Send(key, "data1"), (long)Send(key, "modifierFlags"));
            });
            if (subtype != 8 || VolumeKey(value) is not { } pressed)
                return e;
            // With Option alone, the keys open the sound settings.
            if ((flags & 0xA0000) == 0x80000)
                return e;
            return _volumeKey?.Invoke(pressed.Down ? pressed.Key : null) == true ? IntPtr.Zero : e;
        }
        catch (Exception x)
        {
            // An exception must not leave native code.
            Log.Write("Volume keys", x);
            return e;
        }
    }

    /// <summary>Reads the key and whether it goes down from the data of a media key event.</summary>
    internal static (Hotkey Key, bool Down)? VolumeKey(long data)
    {
        Hotkey? key = ((data >> 16) & 0xFFFF) switch
        {
            0 => Hotkey.VolumeUp,
            1 => Hotkey.VolumeDown,
            7 => Hotkey.Mute,
            _ => null,
        };
        if (key is not { } k)
            return null;
        var down = ((data >> 8) & 0xFF) == 0x0A;
        // Holding the mute key must not toggle it over and over. The last bit marks a repeat.
        return (k, down && !(k == Hotkey.Mute && (data & 1) != 0));
    }
}
