using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Control;
using NetworkTester.Protocol.Messages;

namespace NetworkTester.Engine.Peers;

/// <summary>What the peer link knows about one peer, the input of <see cref="ReachabilityRules"/> (PRP 12 and 14 read it too).</summary>
internal sealed record PeerLinkFacts(
    DeviceId Peer,
    bool Connected,
    DateTimeOffset? LastFrameUtc,
    DateTimeOffset? LastPingReplyUtc,
    string? LastByeReason,
    DateTimeOffset? ByeUtc,
    DialFailure? LastDialFailure,
    string? LastDialFailureText,
    DateTimeOffset? LastDialUtc,
    PeerStatusBody? LastPeerStatus)
{
    public const string AppClosing = "appClosing";

    public static PeerLinkFacts None(DeviceId peer) => new(peer, false, null, null, null, null, null, null, null, null);
}
