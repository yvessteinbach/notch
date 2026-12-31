using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace Notch;

/// <summary>Selectable text with clickable links.</summary>
internal sealed class RichText : SelectableTextBlock
{
    static readonly Cursor Hand = new(StandardCursorType.Hand),
        Beam = new(StandardCursorType.Ibeam);
    protected override Type StyleKeyOverride => typeof(SelectableTextBlock);

    public List<(int From, int To, string Url)> Links { get; } = [];
    public int Written { get; set; }
    string? _pressed;

    string? LinkAt(Point p)
    {
        var hit = TextLayout.HitTestPoint(p);
        return hit.IsInside
            ? Links.Where(l => hit.TextPosition >= l.From && hit.TextPosition < l.To).Select(l => l.Url).FirstOrDefault()
            : null;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        _pressed = LinkAt(e.GetPosition(this));
        base.OnPointerPressed(e);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var link = LinkAt(e.GetPosition(this));
        Cursor = link != null ? Hand : Beam;
        if (!Equals(Tip.GetContent(this), link))
            Tip.SetContent(this, link);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (
            _pressed is { } url
            && url == LinkAt(e.GetPosition(this))
            && SelectionStart == SelectionEnd
            && Uri.TryCreate(url, UriKind.Absolute, out var u)
            && u.Scheme is "http" or "https"
        )
            Platform.Current.Open(u.AbsoluteUri);
        _pressed = null;
    }
}
