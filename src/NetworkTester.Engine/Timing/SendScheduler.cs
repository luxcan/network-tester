using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Timing;

/// <summary>
/// The send schedule of one probe stream (FEATURES 2.3.0): fixed slots <c>first + i × 10⁹ / rate</c> or seeded Poisson
/// gaps with the same mean; from 500 pps the packets due within 1 ms of a wake go out as one batch. Waits through the
/// <see cref="IPreciseWaiter"/> and records every packet's drift (actual − intended send time) in a fixed 1 µs
/// histogram, so recording is O(1) and allocation-free for a run of any length. One owner thread.
/// </summary>
public sealed class SendScheduler
{
    public const int BatchingFromPps = 500;

    private const long NanosecondsPerSecond = 1_000_000_000;
    private const long NanosecondsPerMicrosecond = 1_000;
    private const long MaxSpinWindowNs = 1_000_000;
    private const long MinDriftLimitNs = 1_000_000;
    private const long BatchWindowNs = 1_000_000;
    private const int HistogramMicroseconds = 10_000;
    private const double P99 = 0.99;

    private readonly IMonotonicClock _clock;
    private readonly IPreciseWaiter _waiter;
    private readonly ProbeSchedule _schedule;
    private readonly int _ratePps;
    private readonly long _firstSlotNs;
    private readonly Xoshiro256 _poisson;
    private readonly bool _batching;
    private readonly long[] _driftHistogram = new long[HistogramMicroseconds + 1];
    private long _index;
    private long _nextSlotNs;
    private long _sent;
    private long _late;
    private long _maxDriftNs;

    public SendScheduler(IMonotonicClock clock, IPreciseWaiter waiter, ProbeSchedule schedule, int ratePps, long firstSlotNs, ulong poissonSeed)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(waiter);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ratePps);
        ArgumentOutOfRangeException.ThrowIfNegative(firstSlotNs);
        if (!Enum.IsDefined(schedule))
        {
            throw new ArgumentOutOfRangeException(nameof(schedule), schedule, "Unknown schedule.");
        }

        _clock = clock;
        _waiter = waiter;
        _schedule = schedule;
        _ratePps = ratePps;
        _firstSlotNs = firstSlotNs;
        _poisson = new Xoshiro256(poissonSeed);
        _batching = ratePps >= BatchingFromPps;
        IntervalNs = NanosecondsPerSecond / ratePps;
        SpinWindowNs = SpinWindowFor(ratePps);
        DriftLimitNs = Math.Max(IntervalNs / 10, MinDriftLimitNs);
        _nextSlotNs = firstSlotNs;
    }

    /// <summary>The nominal gap between slots (20 ms at 50 pps).</summary>
    public long IntervalNs { get; }

    /// <summary>
    /// min(1 ms, interval): the Spike measured the high-resolution timer waking 0.3–1.0 ms late, so a narrower spin
    /// cannot meet the 0.2 ms p99 (docs/spike-report.md § 1; PRP 09 Deviations).
    /// </summary>
    public long SpinWindowNs { get; }

    /// <summary>A packet is "sent late" beyond max(10 % of the interval, 1 ms) (M-16).</summary>
    public long DriftLimitNs { get; }

    public static long SpinWindowFor(int ratePps)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ratePps);
        return Math.Min(MaxSpinWindowNs, NanosecondsPerSecond / ratePps);
    }

    /// <summary>
    /// Blocks until the next slot is due and writes the intended send time of each packet to send now into
    /// <paramref name="intendedNs"/>; returns how many (≥ 1), or 0 once <paramref name="ct"/> is cancelled. Without
    /// batching that is exactly one slot; with batching, every slot due within 1 ms of the wake.
    /// </summary>
    public int WaitNextBatch(Span<long> intendedNs, CancellationToken ct)
    {
        if (intendedNs.IsEmpty)
        {
            throw new ArgumentException("Room for at least one slot is needed.", nameof(intendedNs));
        }

        if (ct.IsCancellationRequested)
        {
            return 0;
        }

        _waiter.WaitUntil(_nextSlotNs, ct);
        if (ct.IsCancellationRequested)
        {
            return 0;
        }

        var count = 0;
        intendedNs[count++] = TakeSlot();
        if (_batching)
        {
            var windowEnd = _clock.NowNs() + BatchWindowNs;
            while (count < intendedNs.Length && _nextSlotNs <= windowEnd)
            {
                intendedNs[count++] = TakeSlot();
            }
        }

        return count;
    }

    public void RecordSent(long intendedNs, long actualNs)
    {
        var drift = Math.Max(0, actualNs - intendedNs);
        _sent++;
        if (drift > DriftLimitNs)
        {
            _late++;
        }

        _maxDriftNs = Math.Max(_maxDriftNs, drift);
        _driftHistogram[Math.Min(drift / NanosecondsPerMicrosecond, HistogramMicroseconds)]++;
    }

    public ScheduleDriftStats GetDrift() => new(_sent, _late, DriftLimitNs, P99DriftNs(), _maxDriftNs);

    private long P99DriftNs()
    {
        if (_sent == 0)
        {
            return 0;
        }

        var rank = (long)Math.Ceiling(P99 * _sent);
        long cumulative = 0;
        for (var bucket = 0; bucket < HistogramMicroseconds; bucket++)
        {
            cumulative += _driftHistogram[bucket];
            if (cumulative >= rank)
            {
                return Math.Min(bucket * NanosecondsPerMicrosecond, _maxDriftNs);
            }
        }

        return _maxDriftNs;
    }

    private long TakeSlot()
    {
        var slot = _nextSlotNs;
        _index++;
        _nextSlotNs = _schedule == ProbeSchedule.Fixed
            ? _firstSlotNs + (long)((Int128)_index * NanosecondsPerSecond / _ratePps)
            : slot + PoissonGapNs();
        return slot;
    }

    /// <summary>Exponential with mean 10⁹ / rate (inverse transform of a uniform in (0, 1]).</summary>
    private long PoissonGapNs() =>
        (long)Math.Round(-Math.Log(1.0 - _poisson.NextDouble()) * NanosecondsPerSecond / _ratePps);
}
