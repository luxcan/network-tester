namespace NetworkTester.Domain.Findings;

/// <summary>
/// One code per MVP row of the FEATURES 2.4 Findings table (M-17). The values are stored in <c>FindingsJson</c>:
/// append only, never reorder or renumber.
/// </summary>
public enum FindingCode
{
    CallsVerdict = 1,
    LossBurst = 2,
    LossDirection = 3,
    DirectionalDelayRise = 4,
    LevelShift = 5,
    SteadyHour = 6,
    LargePacketsLost = 7,
    PathMtu = 8,
    Bufferbloat = 9,
    ThroughputReachedRate = 10,
    WindowLimited = 11,
    StreamsEven = 12,
    EcmpSuspect = 13,
    AboveContract = 14,
    HostLimit = 15,
    OtherTraffic = 16,
    AdapterInPath = 17,
    Unreachable = 18,
    NotRunning = 19,
    StoppedAppClosed = 20,
    ConnectFailures = 21,
    SynRetransmitted = 22,
    BadgeEcho = 23,
}
