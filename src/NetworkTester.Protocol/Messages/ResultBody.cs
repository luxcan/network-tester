using NetworkTester.Domain.Specs;

namespace NetworkTester.Protocol.Messages;

/// <summary>
/// The responder's report at the end of a test (protocol.md P-4.1). A test of more than
/// <see cref="MaxProbesPerChunk"/> probes sends several, numbered by <see cref="Chunk"/> from 0, the final one
/// with <see cref="Last"/> true.
/// </summary>
public sealed record ResultBody(
    TestKind Test,
    ResultResponderDto Responder,
    IReadOnlyList<BadgeDto> Badges,
    IReadOnlyList<StreamStatsDto>? TcpStreams = null,
    ResultMtuDto? Mtu = null,
    HostMetricsDto? HostSummary = null,
    int? Chunk = null,
    bool? Last = null)
{
    /// <summary>The ONE chunk size: 8,192 probes fit one 64 KiB frame even at 5-byte receive-time deltas (PRP 06 G11).</summary>
    public const int MaxProbesPerChunk = 8_192;
}
