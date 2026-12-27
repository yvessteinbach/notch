using System.Runtime.InteropServices;
using System.Text;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Notch;

/// <summary>All Win32 calls in one place.</summary>
internal static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X,
            Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left,
            Top,
            Right,
            Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MONITORINFO
    {
        public int Size;
        public RECT Monitor,
            Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct GUITHREADINFO
    {
        public int Size;
        public uint Flags;
        public IntPtr Active,
            Focus,
            Capture,
            MenuOwner,
            MoveSize,
            Caret;
        public RECT CaretRect;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SIZE
    {
        public int W,
            H;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MEMORYSTATUSEX
    {
        public uint Length,
            Load;
        public ulong TotalPhys,
            AvailPhys,
            TotalPage,
            AvailPage,
            TotalVirtual,
            AvailVirtual,
            AvailExtended;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER
    {
        public int Size,
            Width,
            Height;
        public short Planes,
            BitCount;
        public int Compression,
            SizeImage,
            XPpm,
            YPpm,
            ClrUsed,
            ClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAP
    {
        public int Type,
            Width,
            Height,
            WidthBytes;
        public short Planes,
            BitsPixel;
        public IntPtr Bits;
    }

    public const int WM_CLIPBOARDUPDATE = 0x031D,
        WM_HOTKEY = 0x0312,
        WM_MOUSEACTIVATE = 0x0021,
        MA_NOACTIVATE = 3,
        WM_POWERBROADCAST = 0x0218,
        PBT_POWERSETTINGCHANGE = 0x8013;
    public const uint MOD_ALT = 1,
        MOD_CONTROL = 2,
        MOD_NOREPEAT = 0x4000;

    [DllImport("user32.dll")]
    public static extern bool GetCursorPos(out POINT p);

    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    public static extern bool AddClipboardFormatListener(IntPtr h);

    [DllImport("user32.dll")]
    public static extern bool RemoveClipboardFormatListener(IntPtr h);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);

    [DllImport("user32.dll")]
    public static extern bool UnregisterHotKey(IntPtr h, int id);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    static extern IntPtr GetWindowLongPtr(IntPtr h, int i);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);

    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr h);

    [DllImport("kernel32.dll")]
    static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);

    [DllImport("kernel32.dll")]
    static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX s);

    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr h, out RECT r);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr h, StringBuilder s, int n);

    [DllImport("user32.dll")]
    static extern IntPtr MonitorFromWindow(IntPtr h, uint f);

    [DllImport("user32.dll")]
    static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);

    [DllImport("user32.dll")]
    static extern bool GetGUIThreadInfo(uint thread, ref GUITHREADINFO i);

    [DllImport("user32.dll")]
    static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(IntPtr o);

    [DllImport("gdi32.dll")]
    static extern int GetObject(IntPtr o, int size, out BITMAP b);

    [DllImport("gdi32.dll")]
    static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER bi, uint usage);

    [DllImport("user32.dll")]
    static extern IntPtr GetDC(IntPtr h);

    [DllImport("user32.dll")]
    static extern int ReleaseDC(IntPtr h, IntPtr dc);

    [DllImport("user32.dll")]
    static extern short GetKeyState(int key);

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr RegisterPowerSettingNotification(IntPtr h, ref Guid setting, int flags);

    [DllImport("user32.dll")]
    public static extern bool UnregisterPowerSettingNotification(IntPtr handle);

    static readonly Guid BrightnessSetting = new("aded5e82-b909-4619-9949-f5d71dac0bcb");

    /// <summary>Reports changes of the display brightness as WM_POWERBROADCAST, the first one immediately.</summary>
    public static IntPtr WatchBrightness(IntPtr h)
    {
        var id = BrightnessSetting;
        return RegisterPowerSettingNotification(h, ref id, 0);
    }

    /// <summary>Brightness in percent from such a message.</summary>
    public static int? BrightnessOf(IntPtr lp) =>
        Marshal.PtrToStructure<Guid>(lp) == BrightnessSetting && Marshal.ReadInt32(lp, 16) >= 4 ? Marshal.ReadInt32(lp, 20) : null;

    public static bool CapsLock => (GetKeyState(0x14) & 1) != 0;
    public static bool LeftButtonDown => GetAsyncKeyState(1) < 0;

    public const uint NOACTIVATE = 0x08000000,
        TOOLWINDOW = 0x80;

    /// <summary>For typing, Notch may take the focus as an exception.</summary>
    public static void AllowFocus(IntPtr h, bool on)
    {
        var style = GetWindowLongPtr(h, -20).ToInt64();
        SetWindowLongPtr(h, -20, (IntPtr)(on ? style & ~NOACTIVATE : style | NOACTIVATE));
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref uint value, int size);

    /// <summary>Windows 11 draws a thin light line around windows. Older versions do not know these attributes and ignore them.</summary>
    public static void RemoveBorder(IntPtr h)
    {
        uint square = 1,
            none = 0xFFFFFFFE;
        DwmSetWindowAttribute(h, 33, ref square, sizeof(uint));
        DwmSetWindowAttribute(h, 34, ref none, sizeof(uint));
    }

    [DllImport("gdi32.dll")]
    static extern IntPtr CreateRectRgn(int l, int t, int r, int b);

    [DllImport("user32.dll")]
    static extern int SetWindowRgn(IntPtr h, IntPtr region, bool redraw);

    /// <summary>Clips the window. Clicks outside go to whatever is below. Windows owns the region afterwards.</summary>
    public static void SetRegion(IntPtr h, int l, int t, int r, int b) => SetWindowRgn(h, CreateRectRgn(l, t, r, b), true);

    [StructLayout(LayoutKind.Sequential)]
    struct SYSTEM_POWER_STATUS
    {
        public byte Line,
            Flag,
            Percent,
            Saver;
        public int Left,
            Full;
    }

    [DllImport("kernel32.dll")]
    static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);

    /// <summary>An unknown charge is reported as 255, the remaining time as -1 until it is known.</summary>
    public static Power PowerStatus() =>
        !GetSystemPowerStatus(out var s) || (s.Flag & 128) != 0 || s.Percent > 100 || s.Line > 1
            ? new(false, 1, true, false, default)
            : new(true, s.Percent / 100.0, s.Line == 1, s.Saver == 1, TimeSpan.FromSeconds(Math.Max(0, s.Left)));

    [DllImport("user32.dll")]
    static extern bool SystemParametersInfo(uint action, uint p, out bool value, uint flags);

    public static bool Animations => !SystemParametersInfo(0x1042, 0, out var on, 0) || on;

    [DllImport("user32.dll")]
    public static extern bool MessageBeep(uint type);

    /// <summary>The kernel time already includes the idle time.</summary>
    public static (ulong Idle, ulong Total) CpuTimes() => GetSystemTimes(out var i, out var k, out var u) ? (i, k + u) : default;

    public static double MemoryLoad()
    {
        var s = new MEMORYSTATUSEX { Length = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        return GlobalMemoryStatusEx(ref s) ? s.Load / 100.0 : 0;
    }

    public static void KeepOnTop(IntPtr h) => SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);

    /// <summary>Is a window being moved (rather than a file being dragged)?</summary>
    public static bool IsMovingWindow()
    {
        var i = new GUITHREADINFO { Size = Marshal.SizeOf<GUITHREADINFO>() };
        return GetGUIThreadInfo(0, ref i) && (i.Flags & 2) != 0;
    }

    /// <summary>Is a full-screen app (game, video, presentation) running on the main display?</summary>
    public static bool IsFullscreenAppActive(IntPtr own)
    {
        var h = GetForegroundWindow();
        if (h == IntPtr.Zero || h == own)
            return false;
        var name = new StringBuilder(128);
        GetClassName(h, name, 128);
        if (name.ToString() is "Progman" or "WorkerW" or "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow")
            return false;
        const long WS_CAPTION = 0x00C00000;
        if ((GetWindowLongPtr(h, -16).ToInt64() & WS_CAPTION) == WS_CAPTION)
            return false;
        var mi = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(MonitorFromWindow(h, 2), ref mi) || (mi.Flags & 1) == 0 || !GetWindowRect(h, out var r))
            return false;
        return r.Left <= mi.Monitor.Left && r.Top <= mi.Monitor.Top && r.Right >= mi.Monitor.Right && r.Bottom >= mi.Monitor.Bottom;
    }

    public static void SendPaste()
    {
        const byte CTRL = 0x11,
            V = 0x56;
        keybd_event(CTRL, 0, 0, UIntPtr.Zero);
        keybd_event(V, 0, 0, UIntPtr.Zero);
        keybd_event(V, 0, 2, UIntPtr.Zero);
        keybd_event(CTRL, 0, 2, UIntPtr.Zero);
    }

    // ---- File thumbnails from the Windows shell ----
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(SIZE size, int flags, out IntPtr hbm);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    static extern void SHCreateItemFromParsingName(
        string path,
        IntPtr ctx,
        [In] ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item
    );

    public static Bitmap? Thumbnail(string path, int px)
    {
        IntPtr hbm = IntPtr.Zero;
        try
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var f);
            if (f.GetImage(new SIZE { W = px, H = px }, 0, out hbm) != 0)
                return null;
            GetObject(hbm, Marshal.SizeOf<BITMAP>(), out var b);
            // Negative height: always start at the top, no matter how the shell delivers the image.
            var bi = new BITMAPINFOHEADER
            {
                Size = 40,
                Width = b.Width,
                Height = -b.Height,
                Planes = 1,
                BitCount = 32,
            };
            var data = new byte[b.Width * b.Height * 4];
            var dc = GetDC(IntPtr.Zero);
            var lines = GetDIBits(dc, hbm, 0, (uint)b.Height, data, ref bi, 0);
            ReleaseDC(IntPtr.Zero, dc);
            if (lines == 0)
                return null;
            var hasAlpha = false;
            for (var i = 3; i < data.Length && !hasAlpha; i += 4)
                hasAlpha = data[i] != 0;
            if (!hasAlpha)
                for (var i = 3; i < data.Length; i += 4)
                    data[i] = 255;
            return Pixels.Make(data, new(b.Width, b.Height), hasAlpha ? AlphaFormat.Premul : AlphaFormat.Opaque);
        }
        catch (Exception e) when (e is COMException or IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null;
        }
        finally
        {
            if (hbm != IntPtr.Zero)
                DeleteObject(hbm);
        }
    }
}

/// <summary>Reads the real output level of the default speaker.</summary>
internal sealed class AudioMeter
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    internal class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator
    {
        [PreserveSig]
        int EnumAudioEndpoints(int flow, int mask, out IntPtr devices);

        [PreserveSig]
        int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);

        [PreserveSig]
        int OpenPropertyStore(int access, out IPropertyStore store);

        [PreserveSig]
        int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPropertyStore
    {
        [PreserveSig]
        int GetCount(out int count);

        [PreserveSig]
        int GetAt(int i, out PropertyKey key);

        [PreserveSig]
        int GetValue(ref PropertyKey key, out PropVariant value);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    internal struct PropertyKey
    {
        public Guid Set;
        public int Id;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PropVariant
    {
        public ushort Type,
            A,
            B,
            C;
        public IntPtr Value,
            Rest;
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioMeterInformation
    {
        [PreserveSig]
        int GetPeakValue(out float peak);
    }

    IAudioMeterInformation? _meter;
    DateTime _nextLookup;

    public float Peak()
    {
        // Fetch again every 3 s to follow a change of the output device.
        if (DateTime.UtcNow > _nextLookup)
        {
            _nextLookup = DateTime.UtcNow.AddSeconds(3);
            _meter = null;
            try
            {
                var en = (IMMDeviceEnumerator)new MMDeviceEnumerator();
                if (en.GetDefaultAudioEndpoint(0, 1, out var dev) == 0)
                {
                    var iid = typeof(IAudioMeterInformation).GUID;
                    if (dev.Activate(ref iid, 23, IntPtr.Zero, out var o) == 0)
                        _meter = (IAudioMeterInformation)o;
                }
            }
            catch (Exception e) when (e is COMException or InvalidCastException) { }
        }
        return _meter != null && _meter.GetPeakValue(out var p) == 0 ? p : 0;
    }
}
