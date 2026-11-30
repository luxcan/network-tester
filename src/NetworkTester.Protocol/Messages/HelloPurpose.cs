namespace NetworkTester.Protocol.Messages;

/// <summary><c>Hello.purpose</c> (protocol.md P-5): <c>"pair"</c>, <c>"test"</c>, <c>"peerLink"</c>, <c>"reachability"</c>.</summary>
public enum HelloPurpose
{
    Pair,
    Test,
    PeerLink,
    Reachability,
}
