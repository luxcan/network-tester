using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace NetworkTester.App.Theme.Converters;

/// <summary>
/// A state enum → the <c>Brush.*</c> token of ui-conventions U-9, looked up in the application's resources: never a
/// brush built in code (PRP 15 § 7, <c>Code_NoColorLiterals_InAppCSharp</c>). Anything that is not a <typeparamref name="TState"/>
/// gives <see cref="DependencyProperty.UnsetValue"/>, so the binding falls back; null gives <see cref="NullTokenKey"/>.
/// </summary>
public abstract class TokenBrushConverter<TState> : IValueConverter
    where TState : struct, Enum
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var key = value switch
        {
            TState state => TokenKey(state),
            null => NullTokenKey,
            _ => null,
        };
        return key is not null && Application.Current?.TryFindResource(key) is Brush brush ? brush : DependencyProperty.UnsetValue;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException("State colours are one-way.");

    /// <summary>The <c>Brush.*</c> key for <paramref name="state"/> (Theme/Tokens.xaml).</summary>
    public abstract string TokenKey(TState state);

    /// <summary>The key for a null value (a nullable state that means "plain"); null = unset, the binding falls back.</summary>
    public virtual string? NullTokenKey => null;
}
