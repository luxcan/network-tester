using System.Net;
using NetworkTester.Domain.HostMetrics;

namespace NetworkTester.Engine.Platform;

/// <summary>
/// This PC's host metrics (measurement.md M-20, PRP 13): no admin, no performance-counter category names. One instance
/// per engine, thread-safe: several runs may sample at once (this device initiating one run while serving another).
/// <see cref="Sample"/> keeps the previous counters per caller, keyed by the <see cref="NicFacts"/> INSTANCE the caller got
/// from its own <see cref="DescribeRouteTo"/>, so each run's card counts, UDP drops and retransmits cover its own seconds.
/// </summary>
public interface IHostMetricsSource
{
    /// <summary>The egress interface the route to <paramref name="peer"/> uses: name, speed, duplex, type. Once per run, not hot (it may read WMI).</summary>
    NicFacts DescribeRouteTo(IPAddress peer);

    /// <summary>
    /// One second's sample: CPU, own CPU, the card's counters as deltas since the previous call, other traffic =
    /// interface bytes − the cumulative test bytes given here (as deltas), system UDP drops and TCP retransmits.
    /// <see cref="HostMetricsSample.ClockText"/> and <see cref="HostMetricsSample.PacingCpuPct"/> are the sampler's.
    /// </summary>
    HostMetricsSample Sample(NicFacts nic, long testBytesIn, long testBytesOut);

    /// <summary>The signed-in session is locked (WTS query; shared with PRP 14's power events).</summary>
    bool IsSessionLocked();
}
