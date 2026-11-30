using System.Windows;

namespace NetworkTester.App.Controls;

/// <summary>
/// The "invalid field" flag (ui-conventions U-8): the implicit TextBox and ComboBox styles turn the border
/// <c>Brush.Error</c> while it is set. View models expose a bool; the view sets this from it.
/// </summary>
public static class FieldState
{
    public static readonly DependencyProperty IsInvalidProperty = DependencyProperty.RegisterAttached(
        "IsInvalid", typeof(bool), typeof(FieldState), new FrameworkPropertyMetadata(false));

    public static bool GetIsInvalid(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(IsInvalidProperty);
    }

    public static void SetIsInvalid(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(IsInvalidProperty, value);
    }
}
