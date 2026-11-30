using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Domain.Throughput;

/// <summary>
/// What one throughput direction measured (PRP 10). <see cref="Intervals"/> are the receiver's seconds, omit seconds
/// included (<see cref="ThroughputInterval.IsOmit"/>). <see cref="BytesAfterOmit"/> and <see cref="SpanAfterOmitNs"/>
/// are on the receiver's clock, from the omit boundary to the last byte or the granted end (M-13, PRP 03 G11).
/// <see cref="SenderStats"/> is empty when SIO_TCP_INFO was unavailable.
/// </summary>
public sealed record ThroughputDirectionRaw(
    TestDirection Direction,
    int RateMbps,
    TimeSpan GrantedDuration,
    IReadOnlyList<ThroughputInterval> Intervals,
    long BytesAfterOmit,
    long SpanAfterOmitNs,
    IReadOnlyList<StreamTcpStats> SenderStats,
    string AutoTuningLevel)
{
    private readonly int _rateMbps = RequirePositive(RateMbps, nameof(RateMbps));
    private readonly IReadOnlyList<ThroughputInterval> _intervals = RequireNotNull(Intervals, nameof(Intervals));
    private readonly long _bytesAfterOmit = RequireNotNegative(BytesAfterOmit, nameof(BytesAfterOmit));
    private readonly long _spanAfterOmitNs = RequireNotNegative(SpanAfterOmitNs, nameof(SpanAfterOmitNs));
    private readonly IReadOnlyList<StreamTcpStats> _senderStats = RequireNotNull(SenderStats, nameof(SenderStats));
    private readonly string _autoTuningLevel = RequireNotNull(AutoTuningLevel, nameof(AutoTuningLevel));

    public int RateMbps
    {
        get => _rateMbps;
        init => _rateMbps = RequirePositive(value, nameof(RateMbps));
    }

    public IReadOnlyList<ThroughputInterval> Intervals
    {
        get => _intervals;
        init => _intervals = RequireNotNull(value, nameof(Intervals));
    }

    public long BytesAfterOmit
    {
        get => _bytesAfterOmit;
        init => _bytesAfterOmit = RequireNotNegative(value, nameof(BytesAfterOmit));
    }

    public long SpanAfterOmitNs
    {
        get => _spanAfterOmitNs;
        init => _spanAfterOmitNs = RequireNotNegative(value, nameof(SpanAfterOmitNs));
    }

    public IReadOnlyList<StreamTcpStats> SenderStats
    {
        get => _senderStats;
        init => _senderStats = RequireNotNull(value, nameof(SenderStats));
    }

    /// <summary>Windows receive-window auto-tuning level on the receiver (ITcpSettingsInfo), e.g. "normal".</summary>
    public string AutoTuningLevel
    {
        get => _autoTuningLevel;
        init => _autoTuningLevel = RequireNotNull(value, nameof(AutoTuningLevel));
    }

    private static T RequireNotNull<T>(T value, string name)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(value, name);
        return value;
    }

    private static int RequirePositive(int value, string name)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, name);
        return value;
    }

    private static long RequireNotNegative(long value, string name)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value, name);
        return value;
    }
}
