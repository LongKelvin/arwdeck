using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;

namespace ArwDeck.Converters;

public static class EnumConverters
{
    /// <summary>
    /// value == parameter (parameter is the enum member's name). Two-way for radio buttons: checked → that member,
    /// unchecked → no change.
    /// </summary>
    public static readonly IValueConverter Equal = new EqualConverter();

    sealed class EqualConverter : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value != null && string.Equals(value.ToString(), parameter?.ToString(), StringComparison.Ordinal);

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is true && parameter?.ToString() is { } name && targetType.IsEnum ? Enum.Parse(targetType, name) : BindingOperations.DoNothing;
    }
}
