using System.Windows;
using System.Windows.Controls;

namespace NetworkTester.App.Controls;

/// <summary>
/// Label / value pairs in two columns: children are taken two at a time (label, value); the label column is as wide as
/// the widest label, the value column takes the rest. An odd last child is a label without a value.
/// </summary>
public sealed class KeyValueGrid : Panel
{
    public static readonly DependencyProperty ColumnGapProperty = DependencyProperty.Register(
        nameof(ColumnGap), typeof(double), typeof(KeyValueGrid),
        new FrameworkPropertyMetadata(16.0, FrameworkPropertyMetadataOptions.AffectsMeasure), IsNonNegative);

    public static readonly DependencyProperty RowGapProperty = DependencyProperty.Register(
        nameof(RowGap), typeof(double), typeof(KeyValueGrid),
        new FrameworkPropertyMetadata(4.0, FrameworkPropertyMetadataOptions.AffectsMeasure), IsNonNegative);

    public double ColumnGap
    {
        get => (double)GetValue(ColumnGapProperty);
        set => SetValue(ColumnGapProperty, value);
    }

    public double RowGap
    {
        get => (double)GetValue(RowGapProperty);
        set => SetValue(RowGapProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var infinite = new Size(double.PositiveInfinity, double.PositiveInfinity);
        for (var i = 0; i < InternalChildren.Count; i += 2)
        {
            InternalChildren[i].Measure(infinite);
        }

        var labelWidth = LabelWidth();
        var valueWidth = Math.Max(0, availableSize.Width - labelWidth - ColumnGap);
        var height = 0.0;
        var width = labelWidth;
        var first = true;
        foreach (var (label, value) in Pairs())
        {
            value?.Measure(new Size(valueWidth, double.PositiveInfinity));
            height += RowHeight(label, value) + (first ? 0 : RowGap);
            width = Math.Max(width, labelWidth + ColumnGap + (value?.DesiredSize.Width ?? 0));
            first = false;
        }

        return new Size(double.IsInfinity(availableSize.Width) ? width : Math.Min(width, availableSize.Width), height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var labelWidth = LabelWidth();
        var valueLeft = labelWidth + ColumnGap;
        var valueWidth = Math.Max(0, finalSize.Width - valueLeft);
        var top = 0.0;
        foreach (var (label, value) in Pairs())
        {
            var rowHeight = RowHeight(label, value);
            label.Arrange(new Rect(0, top, labelWidth, rowHeight));
            value?.Arrange(new Rect(valueLeft, top, valueWidth, rowHeight));
            top += rowHeight + RowGap;
        }

        return finalSize;
    }

    private static double RowHeight(UIElement label, UIElement? value) =>
        Math.Max(label.DesiredSize.Height, value?.DesiredSize.Height ?? 0);

    private static bool IsNonNegative(object value) => value is double d && double.IsFinite(d) && d >= 0;

    private double LabelWidth()
    {
        var width = 0.0;
        for (var i = 0; i < InternalChildren.Count; i += 2)
        {
            width = Math.Max(width, InternalChildren[i].DesiredSize.Width);
        }

        return width;
    }

    private IEnumerable<(UIElement Label, UIElement? Value)> Pairs()
    {
        for (var i = 0; i < InternalChildren.Count; i += 2)
        {
            yield return (InternalChildren[i], i + 1 < InternalChildren.Count ? InternalChildren[i + 1] : null);
        }
    }
}
