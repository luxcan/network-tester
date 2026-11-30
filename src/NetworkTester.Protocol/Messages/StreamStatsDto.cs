namespace NetworkTester.Protocol.Messages;

/// <summary>Sender-side TCP statistics of one throughput stream (protocol.md P-4.1, P-12.4).</summary>
public sealed record StreamStatsDto(
    int Stream,
    long RttUs,
    long RetransmittedBytes,
    long BytesSent,
    long CwndBytes,
    string CongestionControl);
