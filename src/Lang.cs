global using static Notch.Texts;

using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;
using Binding = System.Windows.Data.Binding;

namespace Notch;

/// <summary>
/// Die Sprache der Oberfläche. Deutsch steht direkt im Code, jede weitere Sprache ist eine Tabelle mit dem deutschen Text als Schlüssel.
/// Neue Sprache: Tabelle wie <see cref="English"/> anlegen und in <see cref="All"/> eintragen.
/// </summary>
internal sealed partial class Lang : Observable
{
    sealed record Entry(string Code, string Name, string Culture, Dictionary<string, string>? Texts);

    static readonly Entry[] Known = [new("de", "Deutsch", "de-CH", null), new("en", "English", "en-GB", English)];
    static Entry _now = Known[0];

    /// <summary>Quelle für die Bindungen im XAML.</summary>
    public static Lang Live { get; } = new();
    public string Current => Code;

    public static string Code => _now.Code;
    /// <summary>Für Datum und Wochentage. Wer Windows schon in dieser Sprache nutzt, behält sein Land.</summary>
    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("de-CH");
    public static IEnumerable<(string Code, string Name)> All => Known.Select(k => (k.Code, k.Name));
    public static event Action? Changed;

    /// <summary>Texte ohne Übersetzung, für den Selbsttest.</summary>
    internal static readonly HashSet<string> Missing = [];

    /// <summary>Wechselt die Sprache. Ohne gültige Kennung gilt die Sprache von Windows, sonst Englisch.</summary>
    public static void Use(string? code)
    {
        _now = Find(code) ?? Find(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) ?? Find("en")!;
        Culture = CultureInfo.CurrentCulture.TwoLetterISOLanguageName == _now.Code ? CultureInfo.CurrentCulture : CultureInfo.GetCultureInfo(_now.Culture);
        Live.Raise(nameof(Current));
        Changed?.Invoke();

        static Entry? Find(string? code) => Known.FirstOrDefault(k => k.Code == code);
    }

    internal static string Translate(string text)
    {
        if (text == "") return "";
        if (_now.Texts is { } texts)
        {
            if (texts.TryGetValue(text, out var found)) return found;
            Missing.Add(text);
        }
        // Hinter dem Strich steht nur, welche Bedeutung gemeint ist.
        var bar = text.IndexOf('|');
        return bar < 0 ? text : text[..bar];
    }
}

internal static class Texts
{
    /// <summary>Übersetzt einen deutschen Text. Hat ein Wort zwei Bedeutungen, trennt sie ein Zusatz: "Pause|Zustand".</summary>
    public static string T(string text) => Lang.Translate(text);
    public static string T(string text, params object?[] values) => string.Format(Lang.Culture, Lang.Translate(text), values);
    public static string Percent(double value) => Math.Round(value) + (Lang.Code == "en" ? "%" : " %");
}

/// <summary>Übersetzter Text im XAML: Text="{l:Tr 'Hallo'}". Wechselt sofort mit der Sprache.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TrExtension(string text) : MarkupExtension
{
    static readonly Converter Translate = new();

    public override object ProvideValue(IServiceProvider services) =>
        new Binding(nameof(Lang.Current)) { Source = Lang.Live, Mode = BindingMode.OneWay, Converter = Translate, ConverterParameter = text }.ProvideValue(services);

    sealed class Converter : IValueConverter
    {
        public object Convert(object value, Type target, object parameter, CultureInfo culture) => T((string)parameter);
        public object ConvertBack(object value, Type target, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
