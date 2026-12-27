using System.Runtime.InteropServices;

namespace Notch;

/// <summary>Direct macOS calls. Objective-C goes through objc_msgSend, with one entry per signature.</summary>
internal static unsafe partial class Mac
{
    const string ObjC = "/usr/lib/libobjc.A.dylib",
        AppKit = "/System/Library/Frameworks/AppKit.framework/AppKit",
        Graphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics",
        Foundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation",
        Audio = "/System/Library/Frameworks/CoreAudio.framework/CoreAudio",
        IOKit = "/System/Library/Frameworks/IOKit.framework/IOKit",
        Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon",
        Os = "/usr/lib/libSystem.dylib";

    [StructLayout(LayoutKind.Sequential)]
    public struct CGPoint
    {
        public double X,
            Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct CGRect
    {
        public double X,
            Y,
            Width,
            Height;
    }

    [DllImport(ObjC)]
    static extern IntPtr objc_getClass(string name);

    [DllImport(ObjC)]
    static extern IntPtr sel_registerName(string name);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    static extern IntPtr Msg(IntPtr o, IntPtr s);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    static extern IntPtr Msg(IntPtr o, IntPtr s, IntPtr a);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    static extern IntPtr Msg(IntPtr o, IntPtr s, IntPtr a, IntPtr b);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    static extern void MsgBool(IntPtr o, IntPtr s, [MarshalAs(UnmanagedType.I1)] bool a);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    static extern void MsgPoint(IntPtr o, IntPtr s, CGPoint a);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    static extern CGRect MsgRect(IntPtr o, IntPtr s);

    public static IntPtr Class(string name) => objc_getClass(name);

    public static IntPtr Send(IntPtr o, string what) => Msg(o, sel_registerName(what));

    public static IntPtr Send(IntPtr o, string what, IntPtr a) => Msg(o, sel_registerName(what), a);

    public static IntPtr Send(IntPtr o, string what, IntPtr a, IntPtr b) => Msg(o, sel_registerName(what), a, b);

    public static bool Is(IntPtr o, string what) => (Msg(o, sel_registerName(what)) & 0xFF) != 0;

    public static bool Knows(IntPtr o, string what) =>
        (Msg(o, sel_registerName("respondsToSelector:"), sel_registerName(what)) & 0xFF) != 0;

    public static void Set(IntPtr o, string what, bool on) => MsgBool(o, sel_registerName(what), on);

    public static void Set(IntPtr o, string what, CGPoint p) => MsgPoint(o, sel_registerName(what), p);

    public static CGRect Rect(IntPtr o, string what) => MsgRect(o, sel_registerName(what));

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    static extern IntPtr MsgDraw(IntPtr o, IntPtr s, CGRect* area, IntPtr context, IntPtr hints);

    /// <summary>An NSImage in a suitable size. The system owns it, so do not release it.</summary>
    public static IntPtr Drawn(IntPtr image, int px)
    {
        var area = new CGRect { Width = px, Height = px };
        return MsgDraw(image, sel_registerName("CGImageForProposedRect:context:hints:"), &area, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>Releases everything Objective-C creates along the way.</summary>
    public static T Pool<T>(Func<T> work)
    {
        var pool = Send(Send(Class("NSAutoreleasePool"), "alloc"), "init");
        try
        {
            return work();
        }
        finally
        {
            Send(pool, "drain");
        }
    }

    // ---------- Text ----------

    [DllImport(Foundation)]
    static extern IntPtr CFStringCreateWithCString(IntPtr allocator, [MarshalAs(UnmanagedType.LPUTF8Str)] string s, uint encoding);

    [DllImport(Foundation)]
    static extern bool CFStringGetCString(IntPtr s, byte* buffer, nint size, uint encoding);

    [DllImport(Foundation)]
    public static extern void CFRelease(IntPtr o);

    [DllImport(Foundation)]
    static extern nint CFArrayGetCount(IntPtr a);

    [DllImport(Foundation)]
    static extern IntPtr CFArrayGetValueAtIndex(IntPtr a, nint i);

    [DllImport(Foundation)]
    static extern IntPtr CFDictionaryGetValue(IntPtr d, IntPtr key);

    [DllImport(Foundation)]
    static extern bool CFNumberGetValue(IntPtr n, nint type, out int value);

    const uint Utf8 = 0x08000100;

    /// <summary>The caller releases the text with <see cref="CFRelease"/>.</summary>
    public static IntPtr Text(string s) => CFStringCreateWithCString(IntPtr.Zero, s, Utf8);

    public static string Text(IntPtr s)
    {
        if (s == IntPtr.Zero)
            return "";
        var b = stackalloc byte[1024];
        return CFStringGetCString(s, b, 1024, Utf8) ? Marshal.PtrToStringUTF8((IntPtr)b) ?? "" : "";
    }

    // ---------- Pointer and keys ----------

    [DllImport(Graphics)]
    static extern IntPtr CGEventCreate(IntPtr source);

    [DllImport(Graphics)]
    static extern CGPoint CGEventGetLocation(IntPtr e);

    [DllImport(Graphics)]
    [return: MarshalAs(UnmanagedType.I1)]
    static extern bool CGEventSourceButtonState(int state, uint button);

    [DllImport(Graphics)]
    static extern ulong CGEventSourceFlagsState(int state);

    [DllImport(Graphics)]
    static extern IntPtr CGEventCreateKeyboardEvent(IntPtr source, ushort key, [MarshalAs(UnmanagedType.I1)] bool down);

    [DllImport(Graphics)]
    static extern void CGEventSetFlags(IntPtr e, ulong flags);

    [DllImport(Graphics)]
    static extern void CGEventPost(uint tap, IntPtr e);

    [DllImport(Graphics)]
    [return: MarshalAs(UnmanagedType.I1)]
    static extern bool CGRequestPostEventAccess();

    [DllImport(Graphics)]
    static extern uint CGMainDisplayID();

    [DllImport(Graphics)]
    static extern CGRect CGDisplayBounds(uint display);

    public static CGRect MainDisplay => CGDisplayBounds(CGMainDisplayID());
    public static bool ButtonDown => CGEventSourceButtonState(0, 0);
    public static bool CapsLock => (CGEventSourceFlagsState(0) & 0x10000) != 0;

    /// <summary>Pointer position in points, from the top left of the main display.</summary>
    public static CGPoint Mouse
    {
        get
        {
            var e = CGEventCreate(IntPtr.Zero);
            var p = CGEventGetLocation(e);
            CFRelease(e);
            return p;
        }
    }

    /// <summary>Presses Cmd+V. The first time, macOS asks for permission under Accessibility.</summary>
    public static void Paste()
    {
        if (!CGRequestPostEventAccess())
            return;
        foreach (var down in new[] { true, false })
        {
            var e = CGEventCreateKeyboardEvent(IntPtr.Zero, 9, down);
            CGEventSetFlags(e, 0x100000);
            CGEventPost(0, e);
            CFRelease(e);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct EventType
    {
        public uint Class,
            Kind;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct HotKeyId
    {
        public uint Signature,
            Id;
    }

    [DllImport(Carbon)]
    static extern IntPtr GetApplicationEventTarget();

    [DllImport(Carbon)]
    static extern int InstallEventHandler(
        IntPtr target,
        delegate* unmanaged<IntPtr, IntPtr, IntPtr, int> handler,
        nuint count,
        EventType* types,
        IntPtr data,
        IntPtr* reference
    );

    [DllImport(Carbon)]
    static extern int RegisterEventHotKey(uint key, uint modifiers, HotKeyId id, IntPtr target, uint options, out IntPtr reference);

    static Action? _pressed;

    /// <summary>⌃⌥V, even while another app is in front.</summary>
    public static bool OnClipboardKey(Action pressed)
    {
        _pressed = pressed;
        var type = new EventType
        {
            Class =
                0x6B657962 /* keyb */
            ,
            Kind = 5, /* pressed */
        };
        return InstallEventHandler(GetApplicationEventTarget(), &Pressed, 1, &type, IntPtr.Zero, null) == 0
            && RegisterEventHotKey(9, 0x1000 | 0x0800, new() { Signature = 0x4E746368, Id = 1 }, GetApplicationEventTarget(), 0, out _)
                == 0;
    }

    [UnmanagedCallersOnly]
    static int Pressed(IntPtr call, IntPtr e, IntPtr data)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() => _pressed?.Invoke());
        return 0;
    }

    // ---------- State ----------

    [DllImport(IOKit)]
    static extern IntPtr IOPSCopyPowerSourcesInfo();

    [DllImport(IOKit)]
    static extern IntPtr IOPSCopyPowerSourcesList(IntPtr info);

    [DllImport(IOKit)]
    static extern IntPtr IOPSGetPowerSourceDescription(IntPtr info, IntPtr source);

    [DllImport(Os)]
    static extern uint mach_host_self();

    [DllImport(Os)]
    static extern int host_statistics(uint host, int flavor, uint* info, ref uint count);

    [DllImport(Os)]
    static extern int host_statistics64(uint host, int flavor, uint* info, ref uint count);

    [DllImport(AppKit)]
    public static extern void NSBeep();

    static uint _host;
    static uint Host => _host != 0 ? _host : _host = mach_host_self();

    public static Power Power()
    {
        var info = IOPSCopyPowerSourcesInfo();
        if (info == IntPtr.Zero)
            return default;
        var list = IOPSCopyPowerSourcesList(info);
        try
        {
            for (nint i = 0; list != IntPtr.Zero && i < CFArrayGetCount(list); i++)
            {
                var d = IOPSGetPowerSourceDescription(info, CFArrayGetValueAtIndex(list, i));
                if (d == IntPtr.Zero || Text(Value("Type")) != "InternalBattery")
                    continue;
                var minutes = Number("Time to Empty");
                return new(
                    true,
                    Math.Clamp((double)Number("Current Capacity") / Math.Max(1, Number("Max Capacity")), 0, 1),
                    Text(Value("Power Source State")) == "AC Power",
                    Send(Class("NSProcessInfo"), "processInfo") is var process
                        && Knows(process, "isLowPowerModeEnabled")
                        && Is(process, "isLowPowerModeEnabled"),
                    minutes > 0 ? TimeSpan.FromMinutes(minutes) : TimeSpan.Zero
                );

                IntPtr Value(string key)
                {
                    var k = Text(key);
                    var v = CFDictionaryGetValue(d, k);
                    CFRelease(k);
                    return v;
                }
                int Number(string key) => Value(key) is var v && v != IntPtr.Zero && CFNumberGetValue(v, 9, out var n) ? n : 0;
            }
            return default;
        }
        finally
        {
            if (list != IntPtr.Zero)
                CFRelease(list);
            CFRelease(info);
        }
    }

    public static (ulong Idle, ulong Total) CpuTimes()
    {
        var t = stackalloc uint[4]; // user, system, idle, nice
        uint n = 4;
        return host_statistics(Host, 3, t, ref n) == 0 ? (t[2], (ulong)t[0] + t[1] + t[2] + t[3]) : default;
    }

    /// <summary>Like "Memory Used" in Activity Monitor: apps, wired and compressed.</summary>
    public static double MemoryLoad()
    {
        var v = stackalloc uint[38];
        uint n = 38;
        if (host_statistics64(Host, 4, v, ref n) != 0)
            return 0;
        var used = ((double)v[35] - v[22] + v[3] + v[32]) * Environment.SystemPageSize;
        return Math.Clamp(used / Math.Max(1, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes), 0, 1);
    }

    // ---------- Sound ----------

    [StructLayout(LayoutKind.Sequential)]
    struct Address
    {
        public uint Selector,
            Scope,
            Element;
    }

    [DllImport(Audio)]
    static extern int AudioObjectGetPropertyData(uint o, Address* a, uint qualifier, IntPtr q, uint* size, void* data);

    [DllImport(Audio)]
    static extern int AudioObjectSetPropertyData(uint o, Address* a, uint qualifier, IntPtr q, uint size, void* data);

    const uint Global = 0x676C6F62,
        Output = 0x6F757470;
    public const uint MainVolume =
            0x766D7663 /* vmvc */
        ,
        Mute = 0x6D757465;

    public static uint Speaker()
    {
        uint id = 0,
            size = 4;
        var a = new Address
        {
            Selector =
                0x644F7574 /* dOut */
            ,
            Scope = Global,
        };
        return AudioObjectGetPropertyData(1, &a, 0, IntPtr.Zero, &size, &id) == 0 ? id : 0;
    }

    public static bool Get<T>(uint device, uint what, out T value)
        where T : unmanaged
    {
        T v = default;
        var size = (uint)sizeof(T);
        var a = new Address { Selector = what, Scope = Output };
        var ok = AudioObjectGetPropertyData(device, &a, 0, IntPtr.Zero, &size, &v) == 0;
        value = v;
        return ok;
    }

    public static void Put<T>(uint device, uint what, T value)
        where T : unmanaged
    {
        var a = new Address { Selector = what, Scope = Output };
        AudioObjectSetPropertyData(device, &a, 0, IntPtr.Zero, (uint)sizeof(T), &value);
    }

    public static string NameOf(uint device)
    {
        IntPtr s = IntPtr.Zero;
        var size = (uint)IntPtr.Size;
        var a = new Address
        {
            Selector =
                0x6C6E616D /* lnam */
            ,
            Scope = Global,
        };
        if (AudioObjectGetPropertyData(device, &a, 0, IntPtr.Zero, &size, &s) != 0 || s == IntPtr.Zero)
            return "";
        var name = Text(s);
        CFRelease(s);
        return name;
    }
}
