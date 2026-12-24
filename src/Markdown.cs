using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using FontFamily = System.Windows.Media.FontFamily;

namespace Notch;

/// <summary>Kleines Markdown für Chat-Antworten: Absätze, Listen, Titel, Code, fett, Links.</summary>
internal static partial class Markdown
{
    static readonly FontFamily Mono = new("Cascadia Mono, Consolas");
    static readonly Brush CodeBack = Frozen(0x1B, 0x1B, 0x1D), InlineBack = Frozen(0x2A, 0x2A, 0x2D), LinkInk = Frozen(0xFF, 0xB3, 0x40);

    static Brush Frozen(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }

    [GeneratedRegex(@"`([^`\n]+)`|\*\*(.+?)\*\*|\[([^\]\n]+)\]\((https?://[^\s)]+)\)|(https?://[^\s<>)]+)")]
    private static partial Regex Inline_();
    [GeneratedRegex(@"^(\s*)([-*+]|\d+[.)])\s+(.*)$")]
    private static partial Regex Item();

    public static void Render(FlowDocument doc, string text)
    {
        doc.Blocks.Clear();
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
                Add(new Paragraph(new Run(title.Trim())) { FontWeight = FontWeights.SemiBold, Margin = new(0, 4, 0, 4) });
            }
            else if (Item().Match(line) is { Success: true } m)
            {
                Flush();
                var indent = Math.Min(m.Groups[1].Length / 2, 3) * 16 + 18;
                var bullet = char.IsDigit(m.Groups[2].Value[0]) ? m.Groups[2].Value : "•";
                var p = new Paragraph { Margin = new(indent, 0, 0, 4), TextIndent = -16 };
                p.Inlines.Add(new Run(bullet + "  "));
                Inlines(p.Inlines, m.Groups[3].Value);
                Add(p);
            }
            else if (line.Trim() == "") Flush();
            else plain.Add(line);
        }
        Flush();
        if (doc.Blocks.LastBlock is { } last) last.Margin = new(last.Margin.Left, last.Margin.Top, 0, 0);

        void Add(Block b) => doc.Blocks.Add(b);
        void Code(List<string> code) => Add(new Paragraph(new Run(string.Join('\n', code))) { FontFamily = Mono, FontSize = 12, Background = CodeBack, Padding = new(12, 9, 12, 9), Margin = new(0, 2, 0, 10) });
        void Flush()
        {
            if (plain.Count == 0) return;
            var p = new Paragraph { Margin = new(0, 0, 0, 8) };
            Inlines(p.Inlines, string.Join('\n', plain));
            plain.Clear();
            Add(p);
        }
    }

    static void Inlines(InlineCollection target, string text)
    {
        var at = 0;
        foreach (Match m in Inline_().Matches(text))
        {
            if (m.Index > at) target.Add(new Run(text[at..m.Index]));
            at = m.Index + m.Length;
            if (m.Groups[1].Success) target.Add(new Run(m.Groups[1].Value) { FontFamily = Mono, FontSize = 12, Background = InlineBack });
            else if (m.Groups[2].Success) { var b = new Bold(); Inlines(b.Inlines, m.Groups[2].Value); target.Add(b); }
            else target.Add(Link(m.Groups[3].Success ? m.Groups[3].Value : m.Value, m.Groups[3].Success ? m.Groups[4].Value : m.Value.TrimEnd('.', ',')));
        }
        if (at < text.Length) target.Add(new Run(text[at..]));
    }

    static Hyperlink Link(string label, string url)
    {
        var h = new Hyperlink(new Run(label)) { Foreground = LinkInk, TextDecorations = null, ToolTip = url, Cursor = System.Windows.Input.Cursors.Hand };
        if (Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https")
            h.Click += (_, _) => { try { Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); } catch (System.ComponentModel.Win32Exception e) { Log.Write("Link öffnen", e); } };
        return h;
    }
}
