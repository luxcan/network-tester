using NetworkTester.Domain.Specs;
using NetworkTester.Protocol.Messages;

namespace NetworkTester.Protocol.Tests;

public sealed class ProtocolVersionsTests
{
    [Fact]
    public void ProtocolVersions_Choose_HighestCommonOrNull()
    {
        ProtocolVersions.Choose(1, 1).Should().Be(1);
        ProtocolVersions.Choose(1, 3).Should().Be(1);
        ProtocolVersions.Choose(2, 3).Should().BeNull();
        ProtocolVersions.Choose(1, 0).Should().BeNull();
        ProtocolVersions.RangeText.Should().Be("1..1");
    }

    [Fact]
    public void Capabilities_For_EveryTestKind_IsItsCapability()
    {
        Capabilities.For(TestKind.UdpEcho).Should().Be("udp-echo-v1");
        Capabilities.For(TestKind.TcpConnect).Should().Be("tcp-connect-v1");
        Capabilities.For(TestKind.TcpThroughput).Should().Be("tcp-tput-v1");
        Capabilities.For(TestKind.PathMtu).Should().Be("path-mtu-v1");
        Capabilities.All.Should().HaveCount(8).And.OnlyHaveUniqueItems();
    }

    [Fact]
    public void MessageTypes_IsKnown_OnlyTheCatalogue()
    {
        MessageTypes.All.Should().HaveCount(23).And.OnlyHaveUniqueItems();
        MessageTypes.All.Should().OnlyContain(type => MessageTypes.IsKnown(type));
        MessageTypes.IsKnown("hello").Should().BeFalse();
        MessageTypes.IsKnown("FutureThing").Should().BeFalse();
        MessageTypes.IsKnown(null).Should().BeFalse();
    }
}
