using System.Diagnostics.CodeAnalysis;
using NetworkTester.Domain.Devices;

namespace NetworkTester.Domain.Latency;

/// <summary>
/// One minute of monitoring for a pair (M-11, M-22), or one hour once merged (<see cref="IsHourly"/>). The histogram
/// is <see cref="Statistics.LogHistogram.ToBytes"/> output in µs, so hourly percentiles come from merged histograms,
/// never averaged ones (PRP 03 G5).
/// </summary>
public sealed record MinuteRollup(
    DeviceId PeerId,
    DateTimeOffset MinuteUtc,
    int Sent,
    int Received,
    int? LostForward,
    int? LostReverse,
    long? MinUs,
    [property: SuppressMessage("Performance", "CA1819:Properties should not return arrays", Justification = "Serialised histogram bytes, stored as a BLOB (PRP 03 G13).")]
    byte[] HistogramBytes,
    long? JitterMeanUs,
    int LongestGapMs,
    bool UnderLoad,
    string? Label,
    bool IsHourly)
{
    /// <summary>The stored form of <see cref="IsHourly"/> (PRP 05): derived, so the two can never disagree.</summary>
    public RollupResolution Resolution => IsHourly ? RollupResolution.Hour : RollupResolution.Minute;
}
