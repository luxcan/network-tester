namespace NetworkTester.Domain.Clock;

/// <summary>One SNTP check (M-19 step 2): offset = server − this PC, bound = ± round trip / 2, taken at <see cref="AtUtc"/>.</summary>
public sealed record SntpMeasurement(string Server, double OffsetMs, double BoundMs, DateTimeOffset AtUtc)
{
    /// <summary>
    /// Within <see cref="NetworkTesterDefaults.SntpStaleAfter"/> of <paramref name="nowUtc"/>, on either side: a check
    /// stamped in the future (a peer's clock ahead, or this clock stepped back) is fresh only that far ahead.
    /// </summary>
    public bool IsFreshAt(DateTimeOffset nowUtc)
    {
        var age = nowUtc - AtUtc;
        return age <= NetworkTesterDefaults.SntpStaleAfter && age >= -NetworkTesterDefaults.SntpStaleAfter;
    }
}
