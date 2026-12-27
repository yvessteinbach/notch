using System.Runtime.InteropServices;
using Avalonia.Threading;

namespace Notch;

/// <summary>
/// Catches the volume keys before Windows sees them, so its own display never appears.
/// The hook has its own thread: Windows waits for it on every key press, and drawing must not slow down typing.
/// </summary>
internal sealed class VolumeKeys(Action<Hotkey> pressed)
{
    delegate IntPtr Callback(int code, IntPtr message, IntPtr key);

    [StructLayout(LayoutKind.Sequential)]
    struct Message
    {
        public IntPtr Window;
        public uint Id;
        public IntPtr W,
            L;
        public uint Time;
        public int X,
            Y;
        public uint Private;
    }

    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    static extern IntPtr SetWindowsHookEx(int kind, Callback callback, IntPtr module, uint thread);

    [DllImport("user32.dll")]
    static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr key);

    [DllImport("user32.dll", EntryPoint = "GetMessageW")]
    static extern int GetMessage(out Message message, IntPtr window, uint first, uint last);

    [DllImport("user32.dll", EntryPoint = "PeekMessageW")]
    static extern bool PeekMessage(out Message message, IntPtr window, uint first, uint last, uint remove);

    [DllImport("user32.dll", EntryPoint = "PostThreadMessageW")]
    static extern bool PostThreadMessage(uint thread, uint message, IntPtr w, IntPtr l);

    [DllImport("kernel32.dll")]
    static extern uint GetCurrentThreadId();

    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)]
    static extern IntPtr GetModuleHandle(string? name);

    const int KeyboardLowLevel = 13,
        KeyDown = 0x0100,
        SystemKeyDown = 0x0104,
        Quit = 0x0012;

    uint _thread;
    bool _muteHeld;

    public void Start()
    {
        if (_thread != 0)
            return;
        using var ready = new ManualResetEventSlim();
        new Thread(() =>
        {
            // Creates the message queue, so that Stop always reaches this thread.
            PeekMessage(out _, IntPtr.Zero, 0, 0, 0);
            _thread = GetCurrentThreadId();
            ready.Set();
            Callback callback = OnKey;
            var hook = SetWindowsHookEx(KeyboardLowLevel, callback, GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero)
                Log.Write("Volume keys", new System.ComponentModel.Win32Exception());
            while (GetMessage(out _, IntPtr.Zero, 0, 0) > 0) { }
            if (hook != IntPtr.Zero)
                UnhookWindowsHookEx(hook);
            GC.KeepAlive(callback);
        })
        {
            IsBackground = true,
            Name = "Volume keys",
        }.Start();
        ready.Wait();
    }

    public void Stop()
    {
        if (_thread != 0)
            PostThreadMessage(_thread, Quit, IntPtr.Zero, IntPtr.Zero);
        _thread = 0;
    }

    IntPtr OnKey(int code, IntPtr message, IntPtr data)
    {
        // The structure starts with the key code.
        if (code < 0 || KeyOf(Marshal.ReadInt32(data)) is not { } key)
            return CallNextHookEx(IntPtr.Zero, code, message, data);
        var down = message.ToInt64() is KeyDown or SystemKeyDown;
        // Holding the mute key must not toggle it over and over.
        if (down && !(key == Hotkey.Mute && _muteHeld))
            Dispatcher.UIThread.Post(() => pressed(key), DispatcherPriority.Input);
        if (key == Hotkey.Mute)
            _muteHeld = down;
        return 1;
    }

    static Hotkey? KeyOf(int code) =>
        code switch
        {
            0xAD => Hotkey.Mute,
            0xAE => Hotkey.VolumeDown,
            0xAF => Hotkey.VolumeUp,
            _ => null,
        };
}
