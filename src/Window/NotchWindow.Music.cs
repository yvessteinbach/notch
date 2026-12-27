using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace Notch;

/// <summary>Playback controls and the seek bar.</summary>
internal sealed partial class NotchWindow
{
    void OnPlayPause(object? s, RoutedEventArgs e) => Media.PlayPause();

    void OnNext(object? s, RoutedEventArgs e) => Media.Next();

    void OnPrevious(object? s, RoutedEventArgs e) => Media.Previous();

    void OnSeekDown(object? s, PointerPressedEventArgs e)
    {
        if (!Media.CanSeek || !e.Properties.IsLeftButtonPressed)
            return;
        _seeking = true;
        e.Pointer.Capture(Progress);
        OnSeekMove(s, e);
    }

    double SeekRatio(PointerEventArgs e) => Math.Clamp(e.GetPosition(Progress).X / Progress.Bounds.Width, 0, 1);

    void OnSeekMove(object? s, PointerEventArgs e)
    {
        if (!_seeking)
            return;
        ProgressFill.Width = SeekRatio(e) * Progress.Bounds.Width;
        TimeNow.Text = Format(Media.Duration * SeekRatio(e));
    }

    void OnSeekUp(object? s, PointerReleasedEventArgs e)
    {
        if (!_seeking)
            return;
        _seeking = false;
        e.Pointer.Capture(null);
        Media.Seek(Media.Duration * SeekRatio(e));
    }
}
