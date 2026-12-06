using System.Globalization;
using System.Windows.Data;

namespace SonyMediaManager.Converters;

/// <summary>Adds <see cref="Amount"/> to a double binding (selection ring sits just outside the thumbnail).</summary>
public sealed class AddConverter : IValueConverter
{
    public double Amount { get; set; }
    public object Convert(object value, Type t, object p, CultureInfo c) => value is double d ? d + Amount : value;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}
