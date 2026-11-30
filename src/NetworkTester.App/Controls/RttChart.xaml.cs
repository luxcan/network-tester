using System.Windows;
using System.Windows.Controls;
using NetworkTester.Domain.Formatting;
using ScottPlot;

namespace NetworkTester.App.Controls;

/// <summary>
/// RTT per second (ui-conventions U-10): p50 line (<c>Accent</c>, 2 px) over its band (<c>AccentBand</c>), lost probes as
/// 2 px <c>Error</c> ticks at the bottom, under-load spans (<c>Chart.UnderLoad</c>). For Link detail history (PRP 19) also
/// the gaps — outage <c>Red.Background</c>, no data <c>Surface.Window</c>, each labelled in 11 px <c>TextMuted</c> — and
/// the timeline notes as dashed <c>TextMuted</c> markers; a NaN point leaves a hole in the line or band (G5). Code-behind
/// is chart plumbing only (U-11): every value comes from <see cref="Data"/>; redrawn when it changes (the view model
/// replaces it at most once a second, or once a minute for history).
/// </summary>
public partial class RttChart : UserControl
{
    public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
        nameof(Data), typeof(RttChartData), typeof(RttChart), new FrameworkPropertyMetadata(null, OnDataChanged));

    private const double TickHeightFraction = 0.12;
    private const double Headroom = 1.2;
    private const double EmptyTopMs = 10;
    private const float GapLabelSize = 11;
    private const double SecondsPerDay = 86_400;

    public RttChart()
    {
        InitializeComponent();
        ChartPlotStyle.Prepare(PlotHost);
        Redraw();
    }

    public RttChartData? Data
    {
        get => (RttChartData?)GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    private static void OnDataChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((RttChart)d).Redraw();

    private void Redraw()
    {
        var data = Data;
        var total = Math.Max(data?.TotalSeconds ?? 0, 1);
        var plot = ChartPlotStyle.Reset(PlotHost, XLabel(data, total));
        var finiteHighs = data?.BandHighMs.Where(double.IsFinite).ToList() ?? [];
        var finiteP50 = data?.P50Ms.Where(double.IsFinite).ToList() ?? [];
        var top = finiteHighs.Count > 0 ? finiteHighs.Max() * Headroom : finiteP50.Count > 0 ? finiteP50.Max() * Headroom : EmptyTopMs;
        if (data is not null)
        {
            foreach (var (from, to) in data.UnderLoad)
            {
                Span(plot, from, to, "Color.Chart.UnderLoad");
            }

            foreach (var gap in data.Gaps)
            {
                Span(plot, gap.From, gap.To, gap.IsOutage ? "Color.Red.Background" : "Color.Surface.Window");
                var label = plot.Add.Text(gap.Label, gap.From, top);
                label.LabelFontSize = GapLabelSize;
                label.LabelFontColor = ChartPlotStyle.Token("Color.TextMuted");
                label.LabelAlignment = Alignment.UpperLeft;
            }

            DrawSeries(plot, data);
            foreach (var lost in data.LostAtSeconds)
            {
                var tick = plot.Add.Line(lost, 0, lost, top * TickHeightFraction);
                tick.LineColor = ChartPlotStyle.Token("Color.Error");
                tick.LineWidth = 2;
                tick.MarkerSize = 0;
            }

            foreach (var note in data.Notes)
            {
                plot.Add.VerticalLine(note.At, 1, ChartPlotStyle.Token("Color.TextMuted"), LinePattern.Dashed);
                if (note.To is { } end)
                {
                    plot.Add.VerticalLine(end, 1, ChartPlotStyle.Token("Color.TextMuted"), LinePattern.Dashed);
                }
            }
        }

        var start = data?.AxisStartSeconds ?? (data is { XIsWallClock: true, Seconds.Count: > 0 } ? data.Seconds[0] : 0);
        plot.Axes.SetLimits(start, data is { XIsWallClock: true } ? start + total : total, 0, top);
        PlotHost.Refresh();
    }

    /// <summary>The band and the p50 line, one piece per run of finite points (a NaN is a hole, G5).</summary>
    private static void DrawSeries(Plot plot, RttChartData data)
    {
        var xs = data.Seconds.ToArray();
        foreach (var (first, count) in FiniteRuns(i => double.IsFinite(data.BandLowMs[i]) && double.IsFinite(data.BandHighMs[i]), xs.Length))
        {
            var band = plot.Add.FillY(xs[first..(first + count)], data.BandLowMs.Skip(first).Take(count).ToArray(),
                data.BandHighMs.Skip(first).Take(count).ToArray());
            band.FillColor = ChartPlotStyle.Token("Color.AccentBand");
            band.LineWidth = 0;
        }

        foreach (var (first, count) in FiniteRuns(i => double.IsFinite(data.P50Ms[i]), xs.Length))
        {
            var p50 = plot.Add.ScatterLine(xs[first..(first + count)], data.P50Ms.Skip(first).Take(count).ToArray(), ChartPlotStyle.Token("Color.Accent"));
            p50.LineWidth = 2;
            p50.MarkerSize = 0;
        }
    }

    private static IEnumerable<(int First, int Count)> FiniteRuns(Func<int, bool> isFinite, int length)
    {
        var start = -1;
        for (var i = 0; i <= length; i++)
        {
            if (i < length && isFinite(i))
            {
                start = start < 0 ? i : start;
            }
            else if (start >= 0)
            {
                yield return (start, i - start);
                start = -1;
            }
        }
    }

    private static void Span(Plot plot, double from, double to, string colorToken)
    {
        var span = plot.Add.HorizontalSpan(from, to, ChartPlotStyle.Token(colorToken));
        span.LineWidth = 0;
    }

    /// <summary>Run seconds as "m:ss"; history in the viewer's local time, "09:15" up to a day, "26 Nov" beyond (U-10).</summary>
    private static Func<double, string> XLabel(RttChartData? data, double total) =>
        data is { XIsWallClock: true }
            ? total > SecondsPerDay
                ? seconds => DisplayText.Date(DateTimeOffset.FromUnixTimeSeconds((long)seconds), DateTimeOffset.FromUnixTimeSeconds((long)seconds), TimeZoneInfo.Local)
                : seconds => DisplayText.TimeOfDay(DateTimeOffset.FromUnixTimeSeconds((long)seconds), TimeZoneInfo.Local)
            : ChartPlotStyle.ElapsedLabel(total);
}
