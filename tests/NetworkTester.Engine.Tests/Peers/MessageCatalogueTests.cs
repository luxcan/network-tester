using NetworkTester.Protocol.Messages;

namespace NetworkTester.Engine.Tests.Peers;

public sealed class MessageCatalogueTests
{
    /// <summary>P-9.6 / FEATURES 2.7.11: no message can change another device's settings or limits.</summary>
    [Fact]
    public void Engine_NoRemoteControlMessage_ExistsInCatalogue()
    {
        string[] protocolP4 =
        [
            "Hello", "HelloAck", "PairStart", "PairChallenge", "PairConfirm", "PairIdentity", "PairResult", "TestRequest", "TestAccept",
            "TestReject", "Start", "Progress", "Stop", "Result", "ResultAck", "Ping", "Bye", "AddressAnnounce", "PeerStatus",
            "ReachabilityRequest", "ReachabilityReport", "MonitoringMinute", "Error",
        ];
        var declared = typeof(MessageTypes).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!);

        MessageTypes.All.Should().Equal(protocolP4);
        declared.Should().BeEquivalentTo(protocolP4, "every type constant is a P-4 message and none sets the peer's limits");
        MessageTypes.All.Should().NotContain(t => t.Contains("Setting", StringComparison.OrdinalIgnoreCase) || t.Contains("Limit", StringComparison.OrdinalIgnoreCase));
    }
}
