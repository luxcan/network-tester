namespace NetworkTester.Domain.Badges;

/// <summary>
/// The MVP trust badges (FEATURES 2.3.7, M-16). The values are stored in <c>BadgesJson</c>: append only, never
/// reorder or renumber.
/// </summary>
public enum BadgeKind
{
    CpuBound = 1,
    LocalNicLimit = 2,
    AdapterType = 3,
    ScheduleDrift = 4,
    TooFewSamples = 5,
    ResponderBusy = 6,
    HostReceiveDrops = 7,
    NearInstrumentFloor = 8,
    AboveLinkSpeed = 9,
    EcmpLag = 10,
    TimeStep = 11,
    MinimisedOrLocked = 12,
    TcpStatsUnavailable = 13,
    ImpossibleNumbers = 14,
}
