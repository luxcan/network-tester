namespace NetworkTester.Protocol.Messages;

/// <summary>The responder's running counts in <c>Progress</c> (protocol.md P-4.1).</summary>
public sealed record ResponderCountsDto(
    long Received,
    uint HighestSeq,
    long Duplicates,
    long DroppedBadMac,
    long DroppedRateLimited,
    bool Busy,
    bool CpuShort);
