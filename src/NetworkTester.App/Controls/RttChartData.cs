namespace NetworkTester.App.Controls;

/// <summary>
/// What <see cref="RttChart"/> draws (ui-conventions U-10): per-second p50 points as delivered, the band beside them
/// ("min–max" for a run, "p5–p95" for Link detail history, PRP 19), lost-probe ticks, the under-load spans and the gaps.
/// X values are seconds from the run start (<see cref="XIsWallClock"/> false) or, for history, Unix seconds (true).
/// Built only by <see cref="RttChartDataBuilder"/> (and PRP 19's history builder); the chart never computes a value.
/// History (PRP 19): a <see cref="double.NaN"/> in the band (a minute with too few probes for p5 / p95, G5) or in the p50
/// leaves a hole; gaps are shaded and labelled; <see cref="Notes"/> are dashed markers with the note as the tooltip text.
/// </summary>
public sealed record RttChartData(
    IReadOnlyList<double> Seconds,
    IReadOnlyList<double> P50Ms,
    IReadOnlyList<double> BandLowMs,
    IReadOnlyList<double> BandHighMs,
    string BandLabel,
    IReadOnlyList<double> LostAtSeconds,
    IReadOnlyList<(double From, double To)> UnderLoad,
    IReadOnlyList<RttChartGap> Gaps,
    double TotalSeconds,
    bool XIsWallClock)
{
    /// <summary>Timeline notes as markers (Link detail history, PRP 19).</summary>
    public IReadOnlyList<RttChartNote> Notes { get; init; } = [];

    /// <summary>History: the axis starts here (the range's start, Unix seconds) even when the first minute has no data.</summary>
    public double? AxisStartSeconds { get; init; }
}
