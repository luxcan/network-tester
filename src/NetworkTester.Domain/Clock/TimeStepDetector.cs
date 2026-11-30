namespace NetworkTester.Domain.Clock;

/// <summary>
/// M-19 time step: the wall-clock delta minus the monotonic delta jumps by more than the threshold (200 ms) within one
/// window (60 s). Crystal drift (50 ppm ≈ 3 ms a minute) and w32time slewing stay far below it. Fed about once a
/// second from one thread; a step is reported once, then the history starts again from it.
/// </summary>
public sealed class TimeStepDetector
{
    private readonly long _windowNs;
    private readonly long _thresholdNs;
    private readonly Queue<(long MonotonicNs, long DeltaNs)> _history = new();

    public TimeStepDetector()
        : this(NetworkTesterDefaults.TimeStepWindow, NetworkTesterDefaults.TimeStepThreshold)
    {
    }

    public TimeStepDetector(TimeSpan window, TimeSpan threshold)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(window, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(threshold, TimeSpan.Zero);
        _windowNs = window.Ticks * TimeSpan.NanosecondsPerTick;
        _thresholdNs = threshold.Ticks * TimeSpan.NanosecondsPerTick;
    }

    /// <summary>The step when this observation shows one, else null.</summary>
    public TimeStep? Observe(DateTimeOffset wallUtc, long monotonicNs)
    {
        var wallNs = (wallUtc.UtcTicks - DateTimeOffset.UnixEpoch.UtcTicks) * TimeSpan.NanosecondsPerTick;
        var delta = wallNs - monotonicNs;
        while (_history.Count > 0 && monotonicNs - _history.Peek().MonotonicNs > _windowNs)
        {
            _history.Dequeue();
        }

        foreach (var (_, earlier) in _history)
        {
            if (Math.Abs(delta - earlier) > _thresholdNs)
            {
                _history.Clear();
                _history.Enqueue((monotonicNs, delta));
                return new TimeStep(wallUtc, monotonicNs, (delta - earlier) / 1e6);
            }
        }

        _history.Enqueue((monotonicNs, delta));
        return null;
    }
}
