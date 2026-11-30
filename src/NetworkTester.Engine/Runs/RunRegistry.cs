using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;

namespace NetworkTester.Engine.Runs;

/// <summary>
/// Every run active on this device, both roles (this device initiated it, or serves it): the "one Latency run per
/// pair" rule (P-9.5) and the deferred rebind (§8 Q7) read it. Thread-safe.
/// </summary>
internal sealed class RunRegistry
{
    private readonly Lock _lock = new();
    private readonly Dictionary<RunId, ActiveRun> _runs = [];

    /// <summary>Raised (outside the lock) after a run is removed and none is left.</summary>
    public event EventHandler? BecameIdle;

    /// <summary>Raised (outside the lock) after a run is added or removed: PRP 14 pauses monitoring for a Latency run.</summary>
    public event EventHandler<DeviceId>? Changed;

    public bool IsIdle
    {
        get
        {
            lock (_lock)
            {
                return _runs.Count == 0;
            }
        }
    }

    /// <summary>
    /// False when the run id is already registered, or when it is a Latency run and the pair already has another one
    /// (P-9.5): the check and the insert are one step, so two Latency runs on a pair can never both be added.
    /// </summary>
    public bool TryAdd(RunId run, DeviceId peer, ProfileKind profile, bool isInitiator)
    {
        lock (_lock)
        {
            if (profile == ProfileKind.Latency && HasLatencyRunLocked(peer, run))
            {
                return false;
            }

            if (!_runs.TryAdd(run, new ActiveRun(peer, profile, isInitiator)))
            {
                return false;
            }
        }

        Changed?.Invoke(this, peer);
        return true;
    }

    public void Remove(RunId run)
    {
        bool idle;
        ActiveRun? removed;
        lock (_lock)
        {
            if (!_runs.Remove(run, out removed))
            {
                return;
            }

            idle = _runs.Count == 0;
        }

        Changed?.Invoke(this, removed.Peer);
        if (idle)
        {
            BecameIdle?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>A Latency run on this pair other than <paramref name="otherThan"/>, in either direction (P-9.5).</summary>
    public bool HasLatencyRun(DeviceId peer, RunId? otherThan = null)
    {
        lock (_lock)
        {
            return HasLatencyRunLocked(peer, otherThan);
        }
    }

    private bool HasLatencyRunLocked(DeviceId peer, RunId? otherThan) =>
        _runs.Any(r => r.Value.Peer == peer && r.Value.Profile == ProfileKind.Latency && r.Key != otherThan);

    private sealed record ActiveRun(DeviceId Peer, ProfileKind Profile, bool IsInitiator);
}
