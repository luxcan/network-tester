namespace NetworkTester.Domain.Statistics;

/// <summary>
/// A gated percentile (M-3): a value, "too few samples" for the percentile asked, or none at all (no samples).
/// </summary>
public readonly record struct PercentileValue(double? Value, bool TooFewSamples)
{
    public static PercentileValue TooFew { get; } = new(null, true);

    /// <summary>No samples at all; not the same as <see cref="TooFew"/>.</summary>
    public static PercentileValue None { get; } = new(null, false);

    public static PercentileValue Of(double value) => new(value, false);
}
