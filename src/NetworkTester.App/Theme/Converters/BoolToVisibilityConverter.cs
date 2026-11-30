using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace NetworkTester.App.Theme.Converters;

/// <summary>true → Visible, false → Collapsed (reversed with <see cref="Invert"/>); view models never expose Visibility (U-11).</summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        (value is true) != Invert ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException("Visibility is one-way.");
}
