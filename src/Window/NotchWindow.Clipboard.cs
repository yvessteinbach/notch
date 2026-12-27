using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace Notch;

/// <summary>The list of copied items.</summary>
internal sealed partial class NotchWindow
{
    async void OnClipClick(object? s, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Left || !Over(s, e))
            return;
        var paste = _pasteMode;
        if (!await Copy(Of<ClipItem>(s)))
        {
            ClipHint.Text = T("The clipboard is busy right now");
            return;
        }
        if (!paste)
        {
            ClipHint.Text = T("Copied");
            return;
        }
        Collapse();
        // Notch never had the focus, so Ctrl+V goes to the app in front.
        await Task.Delay(60);
        Os.SendPaste();
    }

    /// <summary>Avalonia also reports the release when the pointer has moved elsewhere.</summary>
    static bool Over(object? s, PointerEventArgs e) => s is Control c && new Rect(c.Bounds.Size).Contains(e.GetPosition(c));

    void OnClipRemove(object? s, RoutedEventArgs e)
    {
        Clips.Items.Remove(Of<ClipItem>(s));
        e.Handled = true;
    }

    void OnClipClear(object? s, RoutedEventArgs e) => Clips.Items.Clear();
}
