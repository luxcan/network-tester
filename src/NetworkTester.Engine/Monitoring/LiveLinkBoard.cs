using System.Collections.Concurrent;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Peers;

namespace NetworkTester.Engine.Monitoring;

/// <summary>
/// What monitoring knows about each pair right now, read by <see cref="PeerDirectory"/> for the Devices row: the live
/// summary (PRP 14 <see cref="LiveSummaryCalculator"/>) and the echo activity (<see cref="ReachabilityRules"/>' echo
/// input). Monitoring writes it, the directory reads it; it exists so neither has to depend on the other. Thread-safe.
/// </summary>
internal sealed class LiveLinkBoard
{
    private readonly ConcurrentDictionary<DeviceId, LiveLinkSummary> _live = new();
    private readonly ConcurrentDictionary<DeviceId, EchoActivity> _echo = new();

    /// <summary>A live summary changed, or a pair's echo started or stopped (not raised per echo). Any thread.</summary>
    public event EventHandler? Changed;

    public LiveLinkSummary? LiveOf(DeviceId peer) => _live.GetValueOrDefault(peer);

    public EchoActivity? EchoOf(DeviceId peer) => _echo.GetValueOrDefault(peer);

    public void SetLive(DeviceId peer, LiveLinkSummary? live)
    {
        if (live is null)
        {
            _live.TryRemove(peer, out _);
        }
        else
        {
            _live[peer] = live;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Monitoring of the pair started (now) or stopped (null).</summary>
    public void SetEchoActive(DeviceId peer, DateTimeOffset? sinceUtc)
    {
        if (sinceUtc is { } since)
        {
            _echo[peer] = new EchoActivity(since, null);
        }
        else
        {
            _echo.TryRemove(peer, out _);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>An echo came back (at most once a second, from the runner's live seconds).</summary>
    public void ReportEcho(DeviceId peer, DateTimeOffset atUtc)
    {
        if (_echo.TryGetValue(peer, out var current))
        {
            _echo.TryUpdate(peer, current with { LastEchoUtc = atUtc }, current);
        }
    }
}
