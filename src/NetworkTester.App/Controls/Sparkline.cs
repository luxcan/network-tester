using System.Windows;
using System.Windows.Media;

namespace NetworkTester.App.Controls;

/// <summary>A 1.5 px polyline of <see cref="Values"/> with no axes (ui-conventions U-10: host-metric sparklines).</summary>
public sealed class Sparkline : FrameworkElement
{
    public const double StrokeThickness = 1.5;

    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(IReadOnlyList<double>), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double?), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    static Sparkline()
    {
        WidthProperty.OverrideMetadata(typeof(Sparkline), new FrameworkPropertyMetadata(100.0));
        HeightProperty.OverrideMetadata(typeof(Sparkline), new FrameworkPropertyMetadata(18.0));
    }

    public IReadOnlyList<double>? Values
    {
        get => (IReadOnlyList<double>?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public Brush? Stroke
    {
        get => (Brush?)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    /// <summary>The value drawn at the top edge; null = the largest value.</summary>
    public double? Maximum
    {
        get => (double?)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    /// <summary>
    /// The polyline inside <paramref name="size"/> (inset by half the stroke): non-finite values are skipped, values clamp to
    /// [0, maximum]; fewer than two values draw nothing.
    /// </summary>
    internal static IReadOnlyList<Point> PointsFor(IReadOnlyList<double> values, double? maximum, Size size)
    {
        ArgumentNullException.ThrowIfNull(values);
        var finite = values.Where(double.IsFinite).ToList();
        if (finite.Count < 2 || size.Width <= StrokeThickness || size.Height <= StrokeThickness)
        {
            return [];
        }

        var top = maximum is { } max && double.IsFinite(max) && max > 0 ? max : Math.Max(finite.Max(), double.Epsilon);
        var inset = StrokeThickness / 2;
        var height = size.Height - StrokeThickness;
        var step = (size.Width - StrokeThickness) / (finite.Count - 1);
        return [.. finite.Select((value, i) =>
            new Point(inset + (i * step), inset + (height * (1 - (Math.Clamp(value, 0, top) / top)))))];
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        if (Values is not { } values || Stroke is not { } stroke)
        {
            return;
        }

        var points = PointsFor(values, Maximum, RenderSize);
        if (points.Count == 0)
        {
            return;
        }

        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(points[0], isFilled: false, isClosed: false);
            context.PolyLineTo([.. points.Skip(1)], isStroked: true, isSmoothJoin: true);
        }

        geometry.Freeze();
        var pen = new Pen(stroke, StrokeThickness) { LineJoin = PenLineJoin.Round };
        pen.Freeze();
        drawingContext.DrawGeometry(null, pen, geometry);
    }
}
