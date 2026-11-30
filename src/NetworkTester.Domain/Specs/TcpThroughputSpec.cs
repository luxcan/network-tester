using System.Text.Json.Serialization;

namespace NetworkTester.Domain.Specs;

/// <summary>
/// One direction of a TCP throughput test (M-13). <see cref="WindowOverrideBytes"/> null = OS auto-tuning; it is
/// always written, even as null, because the wire requires every member without a default (PRP 06).
/// </summary>
public sealed record TcpThroughputSpec(
    TestDirection Direction,
    int RateMbps,
    TimeSpan DurationPerDirection,
    TimeSpan Omit,
    int Streams,
    int WriteBytes,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] int? WindowOverrideBytes) : TestSpec
{
    [JsonIgnore]
    public override TestKind Kind => TestKind.TcpThroughput;
}
