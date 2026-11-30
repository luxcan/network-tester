namespace NetworkTester.App.Controls;

/// <summary>
/// A labelled span on the RTT history chart (PRP 19): an outage (shaded <c>Red.Background</c>) or a span without data —
/// app closed, host down, a Latency run — (shaded <c>Surface.Window</c>), its label in 11 px <c>TextMuted</c> above it.
/// </summary>
public sealed record RttChartGap(double From, double To, string Label, bool IsOutage);
