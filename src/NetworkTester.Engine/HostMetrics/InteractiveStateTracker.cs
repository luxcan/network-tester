using NetworkTester.Engine.Timing;

namespace NetworkTester.Engine.HostMetrics;

/// <summary>
/// Whether the window was minimised or the session locked (contracts gap C-G12, PRP 13), for the informational
/// "Minimised / locked" badge (M-16). The shell reports window-state changes; every running sampler polls the session
/// lock once a second. Times are monotonic ns. One per engine; thread-safe.
/// </summary>
public sealed class InteractiveStateTracker
{
    private readonly IMonotonicClock _clock;
    private readonly Lock _lock = new();
    private bool _minimised;
    private long _minimisedEndNs = long.MinValue;
    private bool _locked;
    private long _lockedEndNs = long.MinValue;
    private long _lastPollNs = long.MinValue;

    public InteractiveStateTracker(IMonotonicClock clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        _clock = clock;
    }

    /// <summary>The app's window was minimised (true) or restored (false); PRP 15's shell calls it on WindowState changes.</summary>
    public void ReportMinimised(bool minimised)
    {
        var nowNs = _clock.NowNs();
        lock (_lock)
        {
            if (_minimised && !minimised)
            {
                _minimisedEndNs = nowNs;
            }

            _minimised = minimised;
        }
    }

    /// <summary>True when the window was minimised or the session locked at any time since <paramref name="sinceNs"/>.</summary>
    public bool WasMinimisedOrLockedSince(long sinceNs, out bool minimised, out bool locked)
    {
        lock (_lock)
        {
            minimised = _minimised || _minimisedEndNs >= sinceNs;
            locked = _locked || _lockedEndNs >= sinceNs;
            return minimised || locked;
        }
    }

    /// <summary>
    /// One poll of the session lock (the sampler's, once a second). A lock seen at the previous poll and gone now is
    /// dated to that previous poll, the last moment it is known to have held: a poll after a long pause between runs
    /// does not make an old lock look recent.
    /// </summary>
    internal void PollLocked(bool locked, long nowNs)
    {
        lock (_lock)
        {
            if (_locked && !locked)
            {
                _lockedEndNs = _lastPollNs;
            }

            _locked = locked;
            _lastPollNs = nowNs;
        }
    }
}
