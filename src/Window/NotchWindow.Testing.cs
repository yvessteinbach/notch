using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace Notch;

/// <summary>Access for the self-test only.</summary>
internal sealed partial class NotchWindow
{
    internal void SettleForTest()
    {
        _w.Snap();
        _h.Snap();
        DrawShape();
        Live.Opacity = _open ? 0 : 1;
        Full.Opacity = _open ? 1 : 0;
    }

    internal void HintForTest(bool on)
    {
        _hint = on;
        UpdateNotch();
    }

    internal void ToastForTest(string t) => ShowToast("", t, 60);

    internal void EndToastForTest()
    {
        EndToast();
    }

    internal void CutoutForTest(Size size)
    {
        Cutout = size;
        ApplyCutout();
        UpdateNotch();
    }

    internal void EndHudForTest()
    {
        _hudEnd.Stop();
        _hud = null;
        UpdateNotch();
    }

    internal Waveform WaveForTest => LiveWave;
}
