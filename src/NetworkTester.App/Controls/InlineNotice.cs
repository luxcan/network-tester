using System.Windows;
using System.Windows.Controls;

namespace NetworkTester.App.Controls;

/// <summary>An inline notice (ui-conventions U-8); the look per <see cref="Kind"/> lives in <c>Theme/Controls.xaml</c>.</summary>
public sealed class InlineNotice : ContentControl
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(InlineNoticeKind), typeof(InlineNotice), new FrameworkPropertyMetadata(InlineNoticeKind.Error));

    static InlineNotice()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(InlineNotice), new FrameworkPropertyMetadata(typeof(InlineNotice)));
        FocusableProperty.OverrideMetadata(typeof(InlineNotice), new FrameworkPropertyMetadata(false));
    }

    public InlineNoticeKind Kind
    {
        get => (InlineNoticeKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }
}
