using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Notch;

/// <summary>
/// Ein Symbol. Der Code ist der aus «Segoe Fluent Icons». Unter Windows kommt es aus dieser Schrift,
/// auf Mac und Linux gibt es sie nicht, dort zeichnet <see cref="Icons"/> es selbst.
/// </summary>
public sealed class Icon : Control
{
    public static readonly StyledProperty<string?> CodeProperty = AvaloniaProperty.Register<Icon, string?>(nameof(Code));
    public static readonly StyledProperty<double> FontSizeProperty = TextElement.FontSizeProperty.AddOwner<Icon>();
    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<Icon>();

    static Icon()
    {
        AffectsRender<Icon>(CodeProperty, ForegroundProperty, FontSizeProperty);
        AffectsMeasure<Icon>(CodeProperty, FontSizeProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<Icon>(false);
    }

    public string? Code { get => GetValue(CodeProperty); set => SetValue(CodeProperty, value); }
    public double FontSize { get => GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    protected override Size MeasureOverride(Size available) => string.IsNullOrEmpty(Code) ? default : new(FontSize, FontSize);

    public override void Render(DrawingContext dc)
    {
        if (Code is not { Length: > 0 } code || Foreground is not { } ink) return;
        if (Icons.Drawn)
        {
            // Etwas grösser als das Feld von 24 x 24, sonst wirken sie neben denen von Windows zu klein.
            var k = FontSize / 21;
            using (dc.PushTransform(Matrix.CreateScale(k, k) * Matrix.CreateTranslation(Bounds.Width / 2 - 12 * k, Bounds.Height / 2 - 12 * k))) Icons.Draw(dc, code[0], ink);
            return;
        }
        var text = new FormattedText(code, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Icons.Segoe, FontSize, ink);
        using (dc.PushTextOptions(new() { TextRenderingMode = TextRenderingMode.Antialias })) dc.DrawText(text, new((Bounds.Width - text.Width) / 2, (Bounds.Height - text.Height) / 2));
    }
}

/// <summary>Eigene Symbole auf 24 x 24, Linien mit runden Enden.</summary>
internal static class Icons
{
    public static bool Drawn { get; set; } = !OperatingSystem.IsWindows();
    public static readonly Typeface Segoe = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    const string Speaker = "M4,9.5 H7.5 L12,5.5 V18.5 L7.5,14.5 H4 Z";
    const string Cell = "M4.5,7.5 H17.5 A2,2 0 0 1 19.5,9.5 V14.5 A2,2 0 0 1 17.5,16.5 H4.5 A2,2 0 0 1 2.5,14.5 V9.5 A2,2 0 0 1 4.5,7.5 Z M22,10.8 V13.2";
    const string Lock = "M6.5,10.5 H17.5 A1.5,1.5 0 0 1 19,12 V19 A1.5,1.5 0 0 1 17.5,20.5 H6.5 A1.5,1.5 0 0 1 5,19 V12 A1.5,1.5 0 0 1 6.5,10.5 Z M12,14.5 V16.5 ";

    static readonly Dictionary<char, (string? Line, string? Fill)> Paths = new()
    {
        ['\uE80F'] = ("M4,10.5 L12,3.8 L20,10.5 V19 A1.5,1.5 0 0 1 18.5,20.5 H15 V14.5 H9 V20.5 H5.5 A1.5,1.5 0 0 1 4,19 Z", null),
        ['\uE8B7'] = ("M3,6.5 A1.5,1.5 0 0 1 4.5,5 H9 L11.5,7.5 H19.5 A1.5,1.5 0 0 1 21,9 V17.5 A1.5,1.5 0 0 1 19.5,19 H4.5 A1.5,1.5 0 0 1 3,17.5 Z", null),
        ['\uE8C8'] = ("M10,3.5 H18 A1.5,1.5 0 0 1 19.5,5 V15 A1.5,1.5 0 0 1 18,16.5 H10 A1.5,1.5 0 0 1 8.5,15 V5 A1.5,1.5 0 0 1 10,3.5 Z M8.5,7.5 H6 A1.5,1.5 0 0 0 4.5,9 V19 A1.5,1.5 0 0 0 6,20.5 H14 A1.5,1.5 0 0 0 15.5,19 V16.5", null),
        ['\uE916'] = ("M12,5.5 A7.5,7.5 0 1 1 11.99,5.5 Z M12,9 V13 M9.5,2.5 H14.5 M18.5,5 L20,6.5", null),
        ['\uE713'] = ("M12,8.8 A3.2,3.2 0 1 1 11.99,8.8 Z M10.4,3 H13.6 L14.2,5.8 L16.4,7.1 L19.1,6.2 L20.7,9 L18.6,10.9 V13.1 L20.7,15 L19.1,17.8 L16.4,16.9 L14.2,18.2 L13.6,21 H10.4 L9.8,18.2 L7.6,16.9 L4.9,17.8 L3.3,15 L5.4,13.1 V10.9 L3.3,9 L4.9,6.2 L7.6,7.1 L9.8,5.8 Z", null),
        ['\uE8D6'] = ("M9,17.5 V5.5 L19,3.5 V15.5 M9,17.5 A2.8,2.8 0 1 1 8.99,17.4 M19,15.5 A2.8,2.8 0 1 1 18.99,15.4", null),
        ['\uF8AC'] = ("M5,5.5 V18.5", "M19,6.2 V17.8 A0.8,0.8 0 0 1 17.8,18.5 L8.8,12.7 A0.8,0.8 0 0 1 8.8,11.3 L17.8,5.5 A0.8,0.8 0 0 1 19,6.2 Z"),
        ['\uF8AD'] = ("M19,5.5 V18.5", "M5,6.2 V17.8 A0.8,0.8 0 0 0 6.2,18.5 L15.2,12.7 A0.8,0.8 0 0 0 15.2,11.3 L6.2,5.5 A0.8,0.8 0 0 0 5,6.2 Z"),
        ['\uF8AE'] = (null, "M6.5,3.5 H8.5 A1.3,1.3 0 0 1 9.8,4.8 V19.2 A1.3,1.3 0 0 1 8.5,20.5 H6.5 A1.3,1.3 0 0 1 5.2,19.2 V4.8 A1.3,1.3 0 0 1 6.5,3.5 Z M15.5,3.5 H17.5 A1.3,1.3 0 0 1 18.8,4.8 V19.2 A1.3,1.3 0 0 1 17.5,20.5 H15.5 A1.3,1.3 0 0 1 14.2,19.2 V4.8 A1.3,1.3 0 0 1 15.5,3.5 Z"),
        ['\uF5B0'] = (null, "M6,4.6 V19.4 A1.2,1.2 0 0 0 7.8,20.4 L20,13 A1.2,1.2 0 0 0 20,11 L7.8,3.6 A1.2,1.2 0 0 0 6,4.6 Z"),
        ['\uE768'] = ("M7,5 V19 L19,12 Z", null),
        ['\uE769'] = ("M8.5,5 V19 M15.5,5 V19", null),
        ['\uE711'] = ("M5,5 L19,19 M19,5 L5,19", null),
        ['\uE710'] = ("M12,4 V20 M4,12 H20", null),
        ['\uE721'] = ("M10.5,4 A6.5,6.5 0 1 1 10.49,4 Z M15.2,15.2 L20.5,20.5", null),
        ['\uE896'] = ("M12,3.5 V15.5 M7,10.5 L12,15.5 L17,10.5 M5,20 H19", null),
        ['\uE73E'] = ("M4.5,12.5 L9.5,17.5 L19.5,6.5", null),
        ['\uE7BA'] = ("M12,4 L21,19.5 H3 Z M12,10 V14 M12,16.7 V16.8", null),
        ['\uE8BD'] = ("M5,4.5 H19 A1.5,1.5 0 0 1 20.5,6 V15 A1.5,1.5 0 0 1 19,16.5 H11 L6.5,20 V16.5 H5 A1.5,1.5 0 0 1 3.5,15 V6 A1.5,1.5 0 0 1 5,4.5 Z M8,8.8 H16 M8,12.2 H13", null),
        ['\uE71A'] = (null, "M7,5 H17 A2,2 0 0 1 19,7 V17 A2,2 0 0 1 17,19 H7 A2,2 0 0 1 5,17 V7 A2,2 0 0 1 7,5 Z"),
        ['\uE74A'] = ("M12,20 V4.5 M5.5,11 L12,4.5 L18.5,11", null),
        ['\uE72E'] = (Lock + "M8,10.5 V7.5 A4,4 0 0 1 16,7.5 V10.5", null),
        ['\uE785'] = (Lock + "M8,10.5 V7.5 A4,4 0 0 1 15.5,5.8", null),
        ['\uE706'] = ("M12,8 A4,4 0 1 1 11.99,8 Z M12,2.5 V4 M12,20 V21.5 M2.5,12 H4 M20,12 H21.5 M5.3,5.3 L6.3,6.3 M17.7,17.7 L18.7,18.7 M5.3,18.7 L6.3,17.7 M17.7,6.3 L18.7,5.3", null),
        ['\uE945'] = ("M13.5,3 L6,13.5 H11.5 L10.5,21 L18,10.5 H12.5 Z", null),
        ['\uE74F'] = (Speaker + " M16,9.5 L21,14.5 M21,9.5 L16,14.5", null),
        ['\uE992'] = (Speaker, null),
        ['\uE993'] = (Speaker + " M15,10 A3,3 0 0 1 15,14", null),
        ['\uE994'] = (Speaker + " M15,10 A3,3 0 0 1 15,14 M17.3,7.6 A6.2,6.2 0 0 1 17.3,16.4", null),
        ['\uE995'] = (Speaker + " M15,10 A3,3 0 0 1 15,14 M17.3,7.6 A6.2,6.2 0 0 1 17.3,16.4 M19.6,5.2 A9.6,9.6 0 0 1 19.6,18.8", null),
        ['\uE7F5'] = ("M7.5,3 H16.5 A1.5,1.5 0 0 1 18,4.5 V19.5 A1.5,1.5 0 0 1 16.5,21 H7.5 A1.5,1.5 0 0 1 6,19.5 V4.5 A1.5,1.5 0 0 1 7.5,3 Z M12,10.5 A3.5,3.5 0 1 1 11.99,10.5 Z M12,6.4 V6.5", null),
        ['\uE7F6'] = ("M4,15 V12 A8,8 0 0 1 20,12 V15 M4,14 H6.5 A1,1 0 0 1 7.5,15 V19 A1,1 0 0 1 6.5,20 H5 A1,1 0 0 1 4,19 Z M20,14 H17.5 A1,1 0 0 0 16.5,15 V19 A1,1 0 0 0 17.5,20 H19 A1,1 0 0 0 20,19 Z", null),
        ['\uE71B'] = ("M10,14 L14,10 M11,7 L13.2,4.8 A4.2,4.2 0 0 1 19.2,10.8 L17,13 M13,17 L10.8,19.2 A4.2,4.2 0 0 1 4.8,13.2 L7,11", null),
        ['\uE8A5'] = ("M6.5,3 H13.5 L18.5,8 V19.5 A1.5,1.5 0 0 1 17,21 H6.5 A1.5,1.5 0 0 1 5,19.5 V4.5 A1.5,1.5 0 0 1 6.5,3 Z M13.5,3 V8 H18.5", null),
        ['\uE74C'] = ("M4,4 H10 V10 H4 Z M14,4 H20 V10 H14 Z M4,14 H10 V20 H4 Z M14,14 H20 V20 H14 Z", null)
    };
    static readonly Dictionary<char, (Geometry? Line, Geometry? Fill)> Parsed = [];

    internal static bool Has(char code) => Paths.ContainsKey(code) || Charge(code) != null;
    /// <summary>E83F ist der volle Akku, E850 bis E859 sind die Stufen darunter.</summary>
    static double? Charge(char code) => code == '\uE83F' ? 1 : code is >= '\uE850' and <= '\uE859' ? (code - '\uE850') / 10.0 : null;

    public static void Draw(DrawingContext dc, char code, IBrush ink)
    {
        if (!Parsed.TryGetValue(code, out var shape))
        {
            var (line, fill) = Charge(code) is { } level ? (Cell, level < 0.05 ? null : FormattableString.Invariant($"M4.8,9.8 H{4.8 + 12.4 * level} V14.2 H4.8 Z")) : Paths.GetValueOrDefault(code);
            Parsed[code] = shape = (line == null ? null : StreamGeometry.Parse(line), fill == null ? null : StreamGeometry.Parse(fill));
        }
        if (shape.Fill != null) dc.DrawGeometry(ink, null, shape.Fill);
        if (shape.Line != null) dc.DrawGeometry(null, new Pen(ink, 1.6, null, PenLineCap.Round, PenLineJoin.Round), shape.Line);
    }
}
