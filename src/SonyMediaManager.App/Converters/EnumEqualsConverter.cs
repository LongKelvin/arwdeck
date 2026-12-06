using System.Globalization;
using System.Windows.Data;

namespace SonyMediaManager.Converters;

/// <summary>Binds a RadioButton to one value of an enum property: IsChecked="{Binding Kind, Converter=..., ConverterParameter=Photos}".</summary>
public sealed class EnumEqualsConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => value?.ToString() == p?.ToString();

    public object ConvertBack(object value, Type t, object p, CultureInfo c) =>
        value is true && p != null ? Enum.Parse(t, p.ToString()!) : Binding.DoNothing;
}
