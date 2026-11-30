namespace NetworkTester.Domain.Profiles;

public enum PhaseKind
{
    Connecting,
    ConnectTime,
    Latency,
    FindMtu,
    ThroughputForward,
    ThroughputReverse,
    LatencyAfterLoad,
    Saving,
}
