using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Sessions;

namespace NetworkTester.App.Features.RunTest;

/// <summary>
/// What the header line is worded from: the directory's view of the peer and what the last preflight found
/// (<see cref="UnreachableText"/> = its dial failure, <see cref="HeavyRefusalText"/> = the peer's "does not allow throughput
/// tests from HQ.", kept from the last heavy preflight).
/// </summary>
internal sealed record RunTestHeaderInputs(
    string PeerName,
    string PeerVersion,
    string LocalName,
    PeerStatus Status,
    DateTimeOffset? LastTestUtc,
    bool PreflightReached,
    string? UnreachableText,
    BusyInfo? LocalBusy,
    BusyInfo? PeerBusy,
    string? HeavyRefusalText,
    DateTimeOffset NowUtc,
    TimeZoneInfo Zone);
