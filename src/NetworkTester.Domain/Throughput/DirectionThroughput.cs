using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Domain.Throughput;

/// <summary>
/// One direction's throughput result (M-13), Mbit/s = 10⁶ bit/s. <see cref="StreamRatio"/> is null and
/// <see cref="AnyStreamEmpty"/> set when a stream received nothing after omit (never ∞, PRP 03 G15). Sender-side
/// values are null without <see cref="StreamStats"/>.
/// </summary>
public sealed record DirectionThroughput(
    TestDirection Direction,
    double GoodputMbps,
    double? P10Mbps,
    double? P90Mbps,
    IReadOnlyList<double> StreamMbps,
    IReadOnlyList<StreamTcpStats> StreamStats,
    double? RetransmitPct,
    double? SmoothedRttMs,
    string? CongestionControl,
    double? PercentOfLinkSpeed,
    double? StreamRatio,
    int RateMbps,
    bool ReachedRate,
    bool WindowLimited,
    bool AnyStreamEmpty);
