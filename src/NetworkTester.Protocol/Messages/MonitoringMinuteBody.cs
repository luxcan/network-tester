namespace NetworkTester.Protocol.Messages;

/// <summary>
/// One finished monitoring minute, sent on the peer link by the pair's designated initiator so the other device's
/// Devices row and link detail show the same values "measured from" it (protocol.md P-4.1, PRP 14 §8 Q1).
/// <see cref="Histogram"/> is the minute's RTT histogram in µs (<c>LogHistogram.ToBytes</c>); <see cref="LostForward"/>
/// and <see cref="LostReverse"/> are null when the responder's chunk for the minute never came (direction unknown).
/// </summary>
public sealed record MonitoringMinuteBody(
    DateTimeOffset MinuteUtc,
    long Sent,
    long Received,
    byte[] Histogram,
    long LongestGapMs,
    bool UnderLoad,
    int RatePps,
    long? LostForward = null,
    long? LostReverse = null,
    long? MinUs = null,
    long? JitterMeanUs = null,
    string? Label = null)
{
    /// <summary>Far above a minute's histogram (one varint pair per non-empty bucket): a bound for a hostile frame.</summary>
    public const int MaxHistogramBytes = 16_384;
}
