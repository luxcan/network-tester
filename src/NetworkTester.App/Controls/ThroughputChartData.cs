namespace NetworkTester.App.Controls;

/// <summary>
/// What <see cref="ThroughputChart"/> draws (ui-conventions U-10): receiver Mbit/s per second for each direction, on one
/// time axis (the reverse direction follows the forward one), the omit (warm-up) seconds flagged so they draw greyed, and
/// the chosen-rate line. Built only by <see cref="ThroughputChartDataBuilder"/>.
/// </summary>
public sealed record ThroughputChartData(
    IReadOnlyList<double> ForwardSeconds,
    IReadOnlyList<double> ForwardMbps,
    IReadOnlyList<bool> ForwardIsOmit,
    IReadOnlyList<double> ReverseSeconds,
    IReadOnlyList<double> ReverseMbps,
    IReadOnlyList<bool> ReverseIsOmit,
    double? RateMbps,
    double TotalSeconds);
