using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Notch;

/// <summary>
/// An icon, identified by its code in Segoe Fluent Icons. On Windows it comes from that font.
/// macOS and Linux do not have the font, so <see cref="Icons"/> draws it there.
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

    public string? Code
    {
        get => GetValue(CodeProperty);
        set => SetValue(CodeProperty, value);
    }
    public double FontSize
    {
        get => GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }
    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    protected override Size MeasureOverride(Size available) => string.IsNullOrEmpty(Code) ? default : new(FontSize, FontSize);

    public override void Render(DrawingContext dc)
    {
        if (Code is not { Length: > 0 } code || Foreground is not { } ink)
            return;
        if (Icons.Drawn)
        {
            // Slightly larger than the 24 x 24 box, otherwise they look small next to the Windows ones.
            var k = FontSize / 21;
            using (
                dc.PushTransform(Matrix.CreateScale(k, k) * Matrix.CreateTranslation(Bounds.Width / 2 - 12 * k, Bounds.Height / 2 - 12 * k))
            )
                Icons.Draw(dc, code[0], ink);
            return;
        }
        var text = new FormattedText(code, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Icons.Segoe, FontSize, ink);
        using (dc.PushTextOptions(new() { TextRenderingMode = TextRenderingMode.Antialias }))
            dc.DrawText(text, new((Bounds.Width - text.Width) / 2, (Bounds.Height - text.Height) / 2));
    }
}
