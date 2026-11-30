using NetworkTester.Domain.Samples;

namespace NetworkTester.Domain.Latency;

/// <summary>
/// Everything a UDP echo run measured, built by the runner (PRP 09) once the responder's <c>Result</c> is in.
/// <see cref="Samples"/> holds one entry per SENT seq in send order (warm-up included), so
/// <c>Samples[i].Seq == FirstSeq + i</c>. <see cref="ReceivedBitmap"/> is the responder's (bit i, LSB-first, set =
/// <c>FirstSeq + i</c> received; empty = unavailable). <see cref="Duplicates"/> lists the seq of every EXTRA copy;
/// the first copy is the sample. Loaded spans come from <see cref="EchoSample.LoadDirection"/>.
/// </summary>
public sealed record LatencyRaw(
    ReadOnlyMemory<EchoSample> Samples,
    uint FirstSeq,
    ReadOnlyMemory<byte> ReceivedBitmap,
    IReadOnlyList<uint> Duplicates,
    DateTimeOffset StartUtc,
    long IntervalNs,
    long LateThresholdNs,
    IReadOnlyList<long> TimeStepsNs,
    int? LocalPmtuCacheBytes)
{
    private readonly IReadOnlyList<uint> _duplicates = RequireList(Duplicates, nameof(Duplicates));
    private readonly long _intervalNs = RequirePositive(IntervalNs, nameof(IntervalNs));
    private readonly long _lateThresholdNs = RequirePositive(LateThresholdNs, nameof(LateThresholdNs));
    private readonly IReadOnlyList<long> _timeStepsNs = RequireList(TimeStepsNs, nameof(TimeStepsNs));

    public IReadOnlyList<uint> Duplicates
    {
        get => _duplicates;
        init => _duplicates = RequireList(value, nameof(Duplicates));
    }

    /// <summary>Nominal send interval (20 ms at 50 pps).</summary>
    public long IntervalNs
    {
        get => _intervalNs;
        init => _intervalNs = RequirePositive(value, nameof(IntervalNs));
    }

    public long LateThresholdNs
    {
        get => _lateThresholdNs;
        init => _lateThresholdNs = RequirePositive(value, nameof(LateThresholdNs));
    }

    /// <summary>Initiator monotonic ns of detected clock steps (PRP 12); each splits the M-8 fit.</summary>
    public IReadOnlyList<long> TimeStepsNs
    {
        get => _timeStepsNs;
        init => _timeStepsNs = RequireList(value, nameof(TimeStepsNs));
    }

    private static IReadOnlyList<T> RequireList<T>(IReadOnlyList<T> value, string name)
    {
        ArgumentNullException.ThrowIfNull(value, name);
        return value;
    }

    private static long RequirePositive(long value, string name)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, name);
        return value;
    }
}
