namespace NetworkTester.Domain.Clock;

/// <summary>
/// Windows' own view of the clock (M-19 step 1), read without localised text (PRP 12 G1). <see cref="IsKnown"/> is
/// false when no language-independent reading worked: the status is then never better than Amber.
/// </summary>
public sealed record WindowsTimeStatus(bool IsKnown, string? Source, DateTimeOffset? LastSyncUtc, bool IsSyncing, double? ErrorEstimateMs)
{
    public static WindowsTimeStatus Unknown { get; } = new(false, null, null, false, null);
}
