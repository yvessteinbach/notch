using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Markup.Xaml;

namespace Notch;

/// <summary>Translated text in XAML: Text="{l:Tr 'Hello'}". Follows the language immediately.</summary>
public sealed class TrExtension(string text) : MarkupExtension
{
    static readonly Converter Translate = new();

    public override object ProvideValue(IServiceProvider services) =>
        new Binding(nameof(Lang.Current))
        {
            Source = Lang.Live,
            Mode = BindingMode.OneWay,
            Converter = Translate,
            ConverterParameter = text,
        };

    sealed class Converter : IValueConverter
    {
        public object? Convert(object? value, Type target, object? parameter, CultureInfo culture) => T((string)parameter!);

        public object? ConvertBack(object? value, Type target, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
