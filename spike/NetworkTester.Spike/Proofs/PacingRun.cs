namespace NetworkTester.Spike.Proofs;

/// <summary>The numbers of one paced loopback UDP echo run.</summary>
internal sealed record PacingRun(
    int PacketsPerSecond,
    int Sent,
    int Received,
    long SendErrorP50Ns,
    long SendErrorP99Ns,
    long SendErrorMaxNs,
    long RttP50Ns,
    long RttP99Ns,
    long RttMaxNs,
    int DriftFlags,
    long TimerLateP50Ns,
    long TimerLateP99Ns,
    double SendBytesPerPacket,
    double ReceiveBytesPerPacket,
    double EchoBytesPerPacket,
    int Gen0Collections,
    int Gen1Collections,
    int Gen2Collections,
    double PacingThreadCpuPercent);
