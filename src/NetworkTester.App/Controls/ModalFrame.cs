using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace NetworkTester.App.Controls;

/// <summary>
/// The U-7 modal shell every modal view uses: header (title, optional × bound to <see cref="CloseCommand"/>), a body that
/// scrolls when it must, and a footer (#F7F7F7, top hairline). The scrim, centring and shadow belong to the shell's
/// modal host, not to this frame.
/// </summary>
public sealed class ModalFrame : HeaderedContentControl
{
    public static readonly DependencyProperty FooterProperty = DependencyProperty.Register(
        nameof(Footer), typeof(object), typeof(ModalFrame), new FrameworkPropertyMetadata(null));

    public static readonly DependencyProperty ShowCloseButtonProperty = DependencyProperty.Register(
        nameof(ShowCloseButton), typeof(bool), typeof(ModalFrame), new FrameworkPropertyMetadata(true));

    public static readonly DependencyProperty CloseCommandProperty = DependencyProperty.Register(
        nameof(CloseCommand), typeof(ICommand), typeof(ModalFrame), new FrameworkPropertyMetadata(null));

    public static readonly DependencyProperty BodyPaddingProperty = DependencyProperty.Register(
        nameof(BodyPadding), typeof(Thickness), typeof(ModalFrame), new FrameworkPropertyMetadata(new Thickness(20, 16, 20, 16)));

    static ModalFrame()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(ModalFrame), new FrameworkPropertyMetadata(typeof(ModalFrame)));
        FocusableProperty.OverrideMetadata(typeof(ModalFrame), new FrameworkPropertyMetadata(false));
    }

    public object? Footer
    {
        get => GetValue(FooterProperty);
        set => SetValue(FooterProperty, value);
    }

    public bool ShowCloseButton
    {
        get => (bool)GetValue(ShowCloseButtonProperty);
        set => SetValue(ShowCloseButtonProperty, value);
    }

    public ICommand? CloseCommand
    {
        get => (ICommand?)GetValue(CloseCommandProperty);
        set => SetValue(CloseCommandProperty, value);
    }

    public Thickness BodyPadding
    {
        get => (Thickness)GetValue(BodyPaddingProperty);
        set => SetValue(BodyPaddingProperty, value);
    }
}
