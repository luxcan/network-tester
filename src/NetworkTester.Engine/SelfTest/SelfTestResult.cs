using NetworkTester.Domain.Badges;

namespace NetworkTester.Engine.SelfTest;

/// <summary>
/// One loopback self-test (M-21), stored as <c>SelfTest.LastJson</c>. Properties only, no tuples (G15): a renamed
/// property would silently lose the stored value, so a frozen-JSON test guards the names. <see cref="FloorMs"/> =
/// max(<see cref="LoopbackJitterMeanMs"/>, <see cref="SchedulingErrorP99Ms"/>) is the instrument floor every jitter
/// figure is compared with; <see cref="MaxTcpMbps"/> is the "This PC can send" upper bound. <see cref="Target"/> is the
/// address used (127.0.0.1, or the bound interface address, G13); <see cref="PeerSessionsDuringTest"/> &gt; 0 means
/// light peer sessions ran meanwhile and the floor is less certain (G14).
/// </summary>
public sealed record SelfTestResult(
    DateTimeOffset AtUtc,
    string AppVersion,
    string OsBuild,
    string Target,
    double LoopbackRttP99Ms,
    double LoopbackJitterMeanMs,
    double SchedulingErrorP99Ms,
    double FloorMs,
    double MaxTcpMbps,
    int UdpPpsAchieved,
    long UdpLost,
    string PowerPlan,
    string AutoTuningLevel,
    IReadOnlyList<NicSpeed> NicSpeeds,
    Level Level,
    IReadOnlyList<string> Issues,
    int PeerSessionsDuringTest);
