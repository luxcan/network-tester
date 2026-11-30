using System.Windows;
using System.Windows.Controls;
using ScottPlot;

namespace NetworkTester.App.Controls;

/// <summary>
/// Throughput per second (ui-conventions U-10): forward <c>Accent</c>, reverse <c>Chart.Reverse</c>, the omit (warm-up)
/// seconds in <c>TextDisabled</c>, the chosen rate as a dashed <c>Chart.RateLine</c>. Code-behind is chart plumbing only
/// (U-11): every value comes from <see cref="Data"/>.
/// </summary>
public partial class ThroughputChart : UserControl
{
    public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
        nameof(Data), typeof(ThroughputChartData), typeof(ThroughputChart), new FrameworkPropertyMetadata(null, OnDataChanged));

    private const double Headroom = 1.25;
    private const double EmptyTopMbps = 10;

    public ThroughputChart()
    {
        InitializeComponent();
        ChartPlotStyle.Prepare(PlotHost);
        Redraw();
    }

    public ThroughputChartData? Data
    {
        get => (ThroughputChartData?)GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    private static void OnDataChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((ThroughputChart)d).Redraw();

    private void Redraw()
    {
        var data = Data;
        var total = Math.Max(data?.TotalSeconds ?? 0, 1);
        var plot = ChartPlotStyle.Reset(PlotHost, ChartPlotStyle.ElapsedLabel(total));
        var top = EmptyTopMbps;
        if (data is not null)
        {
            var peak = data.ForwardMbps.Concat(data.ReverseMbps).Append(data.RateMbps ?? 0).DefaultIfEmpty(0).Max();
            top = Math.Max(peak * Headroom, EmptyTopMbps);
            if (data.RateMbps is { } rate)
            {
                var line = plot.Add.HorizontalLine(rate, 1, ChartPlotStyle.Token("Color.Chart.RateLine"), LinePattern.Dashed);
                line.ExcludeFromLegend = true;
            }

            AddDirection(plot, data.ForwardSeconds, data.ForwardMbps, data.ForwardIsOmit, "Color.Accent");
            AddDirection(plot, data.ReverseSeconds, data.ReverseMbps, data.ReverseIsOmit, "Color.Chart.Reverse");
        }

        plot.Axes.SetLimits(0, total, 0, top);
        PlotHost.Refresh();
    }

    /// <summary>The omit seconds and the first measured second in grey, the measured seconds in the direction's colour.</summary>
    private static void AddDirection(Plot plot, IReadOnlyList<double> seconds, IReadOnlyList<double> mbps, IReadOnlyList<bool> isOmit, string colourKey)
    {
        var omitCount = isOmit.TakeWhile(omit => omit).Count();
        if (omitCount > 0)
        {
            var greyed = Math.Min(omitCount + 1, seconds.Count);
            AddLine(plot, seconds.Take(greyed), mbps.Take(greyed), "Color.TextDisabled");
        }

        if (seconds.Count > omitCount)
        {
            AddLine(plot, seconds.Skip(omitCount), mbps.Skip(omitCount), colourKey);
        }
    }

    private static void AddLine(Plot plot, IEnumerable<double> xs, IEnumerable<double> ys, string colourKey)
    {
        var line = plot.Add.ScatterLine(xs.ToArray(), ys.ToArray(), ChartPlotStyle.Token(colourKey));
        line.LineWidth = 2;
        line.MarkerSize = 0;
    }
}
