using System.Windows;
using System.Windows.Controls;

namespace NetworkTester.App.Controls;

/// <summary>A white card with a hairline border and an optional 13 px SemiBold header (ui-conventions U-3, U-6).</summary>
public sealed class Card : HeaderedContentControl
{
    static Card()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(Card), new FrameworkPropertyMetadata(typeof(Card)));
        FocusableProperty.OverrideMetadata(typeof(Card), new FrameworkPropertyMetadata(false));
    }
}
