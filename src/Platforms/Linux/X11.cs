using System.Runtime.InteropServices;

namespace Notch;

/// <summary>Direct X11 calls. On Wayland, Notch runs through XWayland.</summary>
internal static unsafe class X11
{
    const string X = "libX11.so.6",
        Ext = "libXext.so.6",
        Fixes = "libXfixes.so.3",
        Tst = "libXtst.so.6";

    [StructLayout(LayoutKind.Sequential)]
    public struct Rectangle
    {
        public short X,
            Y;
        public ushort Width,
            Height;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct KeyEvent
    {
        public int Type;
        public nuint Serial;
        public int Synthetic;
        public IntPtr Display;
        public nuint Window,
            Root,
            Sub,
            Time;
        public int X,
            Y,
            RootX,
            RootY;
        public uint State,
            KeyCode;
        public int SameScreen;
    }

    [DllImport(X)]
    public static extern IntPtr XOpenDisplay(IntPtr name);

    [DllImport(X)]
    public static extern int XCloseDisplay(IntPtr d);

    [DllImport(X)]
    public static extern nuint XDefaultRootWindow(IntPtr d);

    [DllImport(X)]
    public static extern int XQueryPointer(
        IntPtr d,
        nuint w,
        out nuint root,
        out nuint child,
        out int rootX,
        out int rootY,
        out int x,
        out int y,
        out uint mask
    );

    [DllImport(X)]
    public static extern int XFlush(IntPtr d);

    [DllImport(X)]
    public static extern int XPending(IntPtr d);

    [DllImport(X)]
    public static extern int XNextEvent(IntPtr d, void* e);

    [DllImport(X)]
    public static extern nuint XInternAtom(IntPtr d, string name, int onlyIfExists);

    [DllImport(X)]
    static extern int XGetWindowProperty(
        IntPtr d,
        nuint w,
        nuint property,
        nint offset,
        nint length,
        int delete,
        nuint type,
        out nuint actual,
        out int format,
        out nuint count,
        out nuint left,
        out nuint* data
    );

    [DllImport(X)]
    static extern int XFree(void* p);

    [DllImport(X)]
    public static extern int XkbGetIndicatorState(IntPtr d, uint device, out uint state);

    [DllImport(X)]
    public static extern byte XKeysymToKeycode(IntPtr d, nuint sym);

    [DllImport(X)]
    public static extern int XGrabKey(IntPtr d, int code, uint modifiers, nuint w, int ownerEvents, int pointerMode, int keyboardMode);

    [DllImport(X)]
    public static extern int XUngrabKey(IntPtr d, int code, uint modifiers, nuint w);

    [DllImport(X)]
    static extern int XSync(IntPtr d, int discard);

    [DllImport(X)]
    static extern IntPtr XSetErrorHandler(IntPtr handler);

    static bool _failed;

    [UnmanagedCallersOnly]
    static int OnError(IntPtr d, IntPtr e)
    {
        _failed = true;
        return 0;
    }

    /// <summary>X11 reports errors later and to the whole process. This waits for them and tells whether everything worked.</summary>
    public static bool Try(IntPtr d, Action work)
    {
        XSync(d, 0);
        var before = XSetErrorHandler((IntPtr)(delegate* unmanaged<IntPtr, IntPtr, int>)&OnError);
        _failed = false;
        work();
        XSync(d, 0);
        XSetErrorHandler(before);
        return !_failed;
    }

    [DllImport(X)]
    public static extern int XSetInputFocus(IntPtr d, nuint w, int revertTo, nuint time);

    [DllImport(X)]
    public static extern int XGetInputFocus(IntPtr d, out nuint w, out int revertTo);

    [DllImport(Ext)]
    public static extern void XShapeCombineRectangles(
        IntPtr d,
        nuint w,
        int kind,
        int x,
        int y,
        Rectangle* r,
        int count,
        int op,
        int ordering
    );

    [DllImport(Fixes)]
    public static extern int XFixesQueryExtension(IntPtr d, out int eventBase, out int errorBase);

    [DllImport(Fixes)]
    public static extern void XFixesSelectSelectionInput(IntPtr d, nuint w, nuint selection, nuint mask);

    [DllImport(Tst)]
    public static extern int XTestFakeKeyEvent(IntPtr d, uint code, int press, nuint delay);

    /// <summary>Values of a property such as _NET_WM_STATE. Empty if it does not exist.</summary>
    public static nuint[] Property(IntPtr d, nuint window, nuint name)
    {
        if (
            XGetWindowProperty(d, window, name, 0, 64, 0, 0, out _, out var format, out var count, out _, out var data) != 0
            || data == null
        )
            return [];
        var all = format == 32 ? new ReadOnlySpan<nuint>(data, (int)count).ToArray() : [];
        XFree(data);
        return all;
    }
}
