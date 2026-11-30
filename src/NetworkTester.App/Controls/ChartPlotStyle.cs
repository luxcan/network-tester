using System.Windows;
using NetworkTester.Domain.Formatting;
using ScottPlot;
using ScottPlot.TickGenerators;
using ScottPlot.WPF;
using MediaColor = System.Windows.Media.Color;
using PlotColor = ScottPlot.Color;

namespace NetworkTester.App.Controls;

/// <summary>
/// Chart plumbing shared by <see cref="RttChart"/> and <see cref="ThroughputChart"/> (ui-conventions U-10, U-11): input
/// off, white surface, <c>Chart.Grid</c> gridlines, 11 px <c>TextMuted</c> tick labels, no frame, no ScottPlot legend.
/// Every colour is a <c>Color.*</c> token from Theme/Tokens.xaml, never a literal.
/// </summary>
internal static class ChartPlotStyle
{
    private const float TickLabelSize = 11;

    public static void Prepare(WpfPlot host)
    {
        ArgumentNullException.ThrowIfNull(host);
        host.UserInputProcessor.Disable();
        host.Menu = null;
    }

    /// <summary>Clears the plot and applies the house look; <paramref name="xLabel"/> formats the bottom ticks.</summary>
    public static Plot Reset(WpfPlot host, Func<double, string> xLabel)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(xLabel);
        var plot = host.Plot;
        plot.Clear();
        var surface = Token("Color.Surface.Card");
        plot.FigureBackground.Color = surface;
        plot.DataBackground.Color = surface;
        plot.Grid.MajorLineColor = Token("Color.Chart.Grid");
        plot.Axes.Bottom.TickGenerator = new NumericAutomatic { LabelFormatter = xLabel, TickDensity = 0.5 };
        plot.Axes.Left.TickGenerator = new NumericAutomatic { LabelFormatter = YLabel, TickDensity = 0.5 };
        foreach (var axis in new IAxis[] { plot.Axes.Bottom, plot.Axes.Left, plot.Axes.Top, plot.Axes.Right })
        {
            axis.FrameLineStyle.Width = 0;
            axis.MajorTickStyle.Length = 0;
            axis.MinorTickStyle.Length = 0;
            axis.TickLabelStyle.FontSize = TickLabelSize;
            axis.TickLabelStyle.ForeColor = Token("Color.TextMuted");
        }

        return plot;
    }

    /// <summary>A <c>Color.*</c> token as a ScottPlot colour; transparent when the resource is missing (no application).</summary>
    public static PlotColor Token(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return Application.Current?.TryFindResource(key) is MediaColor color
            ? new PlotColor(color.R, color.G, color.B, color.A)
            : Colors.Transparent;
    }

    /// <summary>Run-relative seconds as "m:ss" (or "h:mm:ss" once the axis passes an hour).</summary>
    public static Func<double, string> ElapsedLabel(double totalSeconds) =>
        seconds => DisplayText.Elapsed(TimeSpan.FromSeconds(Math.Max(0, seconds)), totalSeconds >= TimeSpan.FromHours(1).TotalSeconds);

    private static string YLabel(double value) => value < 0 ? string.Empty : DisplayText.NumberShort(value);
}
