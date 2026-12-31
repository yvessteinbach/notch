using Avalonia;
using Avalonia.Controls;

namespace Notch;

/// <summary>
/// What Notch shows when the pointer rests on a control: a text, or a function that returns a text, a control or nothing.
/// Notch draws it itself, because the tooltip of the system covers whatever is next to the pointer.
/// Only for what the control does not show already.
/// </summary>
internal sealed class Tip : AvaloniaObject
{
    public static readonly AttachedProperty<object?> ContentProperty = AvaloniaProperty.RegisterAttached<Tip, Control, object?>("Content");

    public static object? GetContent(Control c) => c.GetValue(ContentProperty);

    public static void SetContent(Control c, object? content) => c.SetValue(ContentProperty, content);
}
