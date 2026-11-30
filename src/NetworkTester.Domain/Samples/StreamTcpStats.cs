namespace NetworkTester.Domain.Samples;

/// <summary>Sender-side TCP statistics of one stream (SIO_TCP_INFO).</summary>
public sealed record StreamTcpStats(
    int Stream,
    long RttUs,
    long RetransmittedBytes,
    long BytesSent,
    long CwndBytes,
    string CongestionControl);
