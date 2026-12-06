using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace SonyMediaManager.Converters;

/// <summary>true → Visible, false/null → Collapsed (or the reverse with <see cref="Invert"/>). Non-bool values count as "has a value".</summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object value, Type t, object p, CultureInfo c)
    {
        bool on = value switch { bool b => b, string s => s.Length > 0, null => false, _ => true };
        return on ^ Invert ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}
