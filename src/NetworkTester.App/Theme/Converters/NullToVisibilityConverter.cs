using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace NetworkTester.App.Theme.Converters;

/// <summary>
/// A value (a non-empty string, or any non-null object) → Visible, null or "" → Collapsed (reversed with
/// <see cref="Invert"/>): optional texts and slots collapse when they have nothing to show.
/// </summary>
public sealed class NullToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var hasValue = value is string text ? text.Length > 0 : value is not null;
        return hasValue != Invert ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException("Visibility is one-way.");
}
