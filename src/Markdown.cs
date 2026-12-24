using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Notch;

/// <summary>Kleines Markdown für Chat-Antworten: Absätze, Listen, Titel, Code, fett, Links.</summary>
internal static partial class Markdown
{
    internal static readonly FontFamily Mono = new("Cascadia Mono, Consolas, Menlo, DejaVu Sans Mono, monospace");
    static readonly IBrush CodeBack = Solid(0x1B, 0x1B, 0x1D), InlineBack = Solid(0x2A, 0x2A, 0x2D), LinkInk = Solid(0xFF, 0xB3, 0x40);

    static IBrush Solid(byte r, byte g, byte b) => new ImmutableSolidColorBrush(Color.FromRgb(r, g, b));

    [GeneratedRegex(@"`([^`\n]+)`|\*\*(.+?)\*\*|\[([^\]\n]+)\]\((https?://[^\s)]+)\)|(https?://[^\s<>)]+)")]
    private static partial Regex Inline_();
    [GeneratedRegex(@"^(\s*)([-*+]|\d+[.)])\s+(.*)$")]
    private static partial Regex Item();

    /// <summary>Zeichnet den Text neu. Absätze, die gleich geblieben sind, bleiben stehen, damit eine Markierung nicht verloren geht.</summary>
    public static void Render(StackPanel target, string text)
    {
        var at = 0;
        var plain = new List<string>();
        var lines = text.Replace("\r", "").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.TrimStart().StartsWith("```"))
            {
                Flush();
                var code = new List<string>();
                while (++i < lines.Length && !lines[i].TrimStart().StartsWith("```")) code.Add(lines[i]);
                Code(code);
            }
            else if (line.TrimStart().StartsWith('|'))
            {
                Flush();
                var table = new List<string> { line };
                while (i + 1 < lines.Length && lines[i + 1].TrimStart().StartsWith('|')) table.Add(lines[++i]);
                Code(table);
            }
            else if (line.StartsWith('#') && line.TrimStart('#') is var title && title.StartsWith(' '))
            {
                Flush();
                Add("#" + title, () => Paragraph(title.Trim(), new(0, 4, 0, 4), true));
            }
            else if (Item().Match(line) is { Success: true } m)
            {
                Flush();
                var indent = Math.Min(m.Groups[1].Length / 2, 3) * 16;
                var bullet = char.IsDigit(m.Groups[2].Value[0]) ? m.Groups[2].Value : "•";
                Add(line, () =>
                {
                    var body = Paragraph(m.Groups[3].Value, default);
                    Grid.SetColumn(body, 1);
                    return new Grid
                    {
                        Margin = new(indent + 2, 0, 0, 4), ColumnDefinitions = { new() { Width = GridLength.Auto, MinWidth = 16 }, new() },
                        Children = { new TextBlock { Text = bullet, LineHeight = 20, Margin = new(0, 0, 6, 0) }, body }
                    };
                });
            }
            else if (line.Trim() == "") Flush();
            else plain.Add(line);
        }
        Flush();
        while (target.Children.Count > at) target.Children.RemoveAt(at);

        void Add(string source, Func<Control> make)
        {
            if (at < target.Children.Count && source.Equals(target.Children[at].Tag)) { at++; return; }
            var made = make();
            made.Tag = source;
            if (at < target.Children.Count) target.Children[at] = made; else target.Children.Add(made);
            at++;
        }
        void Code(List<string> code)
        {
            var all = string.Join('\n', code);
            Add("```" + all, () => new Border { Background = CodeBack, CornerRadius = new(8), Padding = new(12, 9, 12, 9), Margin = new(0, 2, 0, 10), Child = new RichText { Text = all, FontFamily = Mono, FontSize = 12, LineHeight = 20, TextWrapping = TextWrapping.Wrap } });
        }
        void Flush()
        {
            if (plain.Count == 0) return;
            var all = string.Join('\n', plain);
            plain.Clear();
            Add(all, () => Paragraph(all, new(0, 0, 0, 8)));
        }
    }

    static RichText Paragraph(string text, Thickness margin, bool title = false)
    {
        var p = new RichText { Margin = margin, FontSize = 13, LineHeight = 20, TextWrapping = TextWrapping.Wrap };
        if (title) p.FontWeight = FontWeight.SemiBold;
        Inlines(p, text, false);
        return p;
    }

    static void Inlines(RichText target, string text, bool bold)
    {
        var at = 0;
        foreach (Match m in Inline_().Matches(text))
        {
            if (m.Index > at) Put(text[at..m.Index]);
            at = m.Index + m.Length;
            if (m.Groups[1].Success) { var r = Put(m.Groups[1].Value); r.FontFamily = Mono; r.FontSize = 12; r.Background = InlineBack; }
            else if (m.Groups[2].Success) Inlines(target, m.Groups[2].Value, true);
            else
            {
                var named = m.Groups[3].Success;
                var from = target.Written;
                Put(named ? m.Groups[3].Value : m.Value).Foreground = LinkInk;
                target.Links.Add((from, target.Written, named ? m.Groups[4].Value : m.Value.TrimEnd('.', ',')));
            }
        }
        if (at < text.Length) Put(text[at..]);

        Run Put(string s)
        {
            var r = new Run(s);
            if (bold) r.FontWeight = FontWeight.Bold;
            target.Inlines!.Add(r);
            target.Written += s.Length;
            return r;
        }
    }
}

/// <summary>Markierbarer Text mit anklickbaren Links.</summary>
internal sealed class RichText : SelectableTextBlock
{
    static readonly Cursor Hand = new(StandardCursorType.Hand), Beam = new(StandardCursorType.Ibeam);
    protected override Type StyleKeyOverride => typeof(SelectableTextBlock);

    public List<(int From, int To, string Url)> Links { get; } = [];
    public int Written { get; set; }
    string? _pressed;

    string? LinkAt(Point p)
    {
        var hit = TextLayout.HitTestPoint(p);
        return hit.IsInside ? Links.Where(l => hit.TextPosition >= l.From && hit.TextPosition < l.To).Select(l => l.Url).FirstOrDefault() : null;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e) { _pressed = LinkAt(e.GetPosition(this)); base.OnPointerPressed(e); }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var link = LinkAt(e.GetPosition(this));
        Cursor = link != null ? Hand : Beam;
        if (!Equals(ToolTip.GetTip(this), link)) ToolTip.SetTip(this, link);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_pressed is { } url && url == LinkAt(e.GetPosition(this)) && SelectionStart == SelectionEnd && Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https") Platform.Current.Open(u.AbsoluteUri);
        _pressed = null;
    }
}
