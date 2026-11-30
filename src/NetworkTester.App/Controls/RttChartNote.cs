namespace NetworkTester.App.Controls;

/// <summary>A timeline note on the RTT history chart (PRP 19): a dashed <c>TextMuted</c> line at <see cref="At"/>, to <see cref="To"/> if set.</summary>
public sealed record RttChartNote(double At, double? To, string Text);
