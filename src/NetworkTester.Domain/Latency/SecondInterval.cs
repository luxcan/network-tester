using NetworkTester.Domain.Specs;

namespace NetworkTester.Domain.Latency;

/// <summary>
/// One second of an on-demand run (M-11), by initiator send time. Counts cover both size classes (late counts as
/// lost); RTT min / p50 / max and J cover small probes only. Max, not p99: a second has too few samples.
/// </summary>
public sealed record SecondInterval(
    int Second,
    DateTimeOffset StartUtc,
    int Sent,
    int Received,
    int Lost,
    double? MinMs,
    double? P50Ms,
    double? MaxMs,
    double? JitterEndMs,
    double? JitterWorstMs,
    TestDirection? UnderLoad);
