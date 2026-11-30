using NetworkTester.Domain.Clock;
using NetworkTester.Engine.Sessions;

namespace NetworkTester.Engine.Peers;

/// <summary>A peer's state as this device sees it: reachability, when it was last heard, its clock, who keeps it busy, live figures.</summary>
public sealed record PeerStatus(
    Reachability Reachability,
    DateTimeOffset? LastHeardUtc,
    ClockStatus Clock,
    BusyInfo? Busy,
    LiveLinkSummary? Live,
    string? RunTestDisabledReason);
