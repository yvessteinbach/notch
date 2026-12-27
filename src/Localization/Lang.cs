global using static Notch.Texts;
using System.Globalization;

namespace Notch;

/// <summary>
/// The language of the interface. English is written directly in the code, every other language is a table keyed by the English text.
/// To add a language, create a table like <see cref="German"/> and register it in <see cref="Known"/>.
/// </summary>
internal sealed partial class Lang : Observable
{
    sealed record Entry(string Code, string Name, string Culture, Dictionary<string, string>? Texts);

    static readonly Entry[] Known = [new("en", "English", "en-GB", null), new("de", "Deutsch", "de-CH", German)];
    static Entry _now = Known[0];

    /// <summary>Source for the bindings in XAML.</summary>
    public static Lang Live { get; } = new();
    public string Current => Code;

    public static string Code => _now.Code;

    /// <summary>For dates and weekdays. If the system already uses this language, its region is kept.</summary>
    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("en-GB");
    public static IEnumerable<(string Code, string Name)> All => Known.Select(k => (k.Code, k.Name));
    public static event Action? Changed;

    /// <summary>Texts without a translation, for the self-test.</summary>
    internal static readonly HashSet<string> Missing = [];

    /// <summary>Switches the language. Without a valid code the system language applies, or English.</summary>
    public static void Use(string? code)
    {
        _now = Find(code) ?? Find(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) ?? Find("en")!;
        Culture =
            CultureInfo.CurrentCulture.TwoLetterISOLanguageName == _now.Code
                ? CultureInfo.CurrentCulture
                : CultureInfo.GetCultureInfo(_now.Culture);
        Live.Raise(nameof(Current));
        Changed?.Invoke();

        static Entry? Find(string? code) => Known.FirstOrDefault(k => k.Code == code);
    }

    internal static string Translate(string text)
    {
        if (text == "")
            return "";
        if (_now.Texts is { } texts)
        {
            if (texts.TryGetValue(text, out var found))
                return found;
            Missing.Add(text);
        }
        // The part after the bar only says which meaning is intended.
        var bar = text.IndexOf('|');
        return bar < 0 ? text : text[..bar];
    }
}

internal static class Texts
{
    /// <summary>Translates an English text. If a text has two meanings, a suffix tells them apart: "On battery|short".</summary>
    public static string T(string text) => Lang.Translate(text);

    public static string T(string text, params object?[] values) => string.Format(Lang.Culture, Lang.Translate(text), values);

    public static string Percent(double value) => Math.Round(value) + (Lang.Code == "en" ? "%" : " %");
}
