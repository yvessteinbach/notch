using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace Notch;

/// <summary>The focus timer page.</summary>
internal sealed partial class NotchWindow
{
    void OnFocusToggle(object? s, RoutedEventArgs e) => Timer.Toggle();

    void OnFocusReset(object? s, RoutedEventArgs e) => Timer.Reset();
}
