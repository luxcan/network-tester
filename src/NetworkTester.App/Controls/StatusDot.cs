using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NetworkTester.App.Controls;

/// <summary>
/// A state dot (ui-conventions U-9): filled in <see cref="Fill"/>, or a 1.5 px ring in it when <see cref="IsHollow"/>
/// ("Not running"). Colour is never the only signal, so a dot always sits beside its text.
/// </summary>
public sealed class StatusDot : Control
{
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(StatusDot), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsHollowProperty = DependencyProperty.Register(
        nameof(IsHollow), typeof(bool), typeof(StatusDot), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DiameterProperty = DependencyProperty.Register(
        nameof(Diameter), typeof(double), typeof(StatusDot),
        new FrameworkPropertyMetadata(8.0, FrameworkPropertyMetadataOptions.AffectsMeasure), IsPositive);

    static StatusDot()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(StatusDot), new FrameworkPropertyMetadata(typeof(StatusDot)));
        FocusableProperty.OverrideMetadata(typeof(StatusDot), new FrameworkPropertyMetadata(false));
    }

    public Brush? Fill
    {
        get => (Brush?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public bool IsHollow
    {
        get => (bool)GetValue(IsHollowProperty);
        set => SetValue(IsHollowProperty, value);
    }

    public double Diameter
    {
        get => (double)GetValue(DiameterProperty);
        set => SetValue(DiameterProperty, value);
    }

    private static bool IsPositive(object value) => value is double d && double.IsFinite(d) && d > 0;
}
