using System.Net.Sockets;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Protocol.Tests.Probes;

public sealed class ProbeLimitsTests
{
    [Theory]
    [InlineData(ProbeType.Echo, AddressFamily.InterNetwork, 71, false)]
    [InlineData(ProbeType.Echo, AddressFamily.InterNetwork, 72, true)]
    [InlineData(ProbeType.Echo, AddressFamily.InterNetwork, 1_472, true)]
    [InlineData(ProbeType.Echo, AddressFamily.InterNetwork, 1_473, false)]
    [InlineData(ProbeType.Echo, AddressFamily.InterNetworkV6, 72, true)]
    [InlineData(ProbeType.Echo, AddressFamily.InterNetworkV6, 1_452, true)]
    [InlineData(ProbeType.Echo, AddressFamily.InterNetworkV6, 1_453, false)]
    [InlineData(ProbeType.Mtu, AddressFamily.InterNetwork, 547, false)]
    [InlineData(ProbeType.Mtu, AddressFamily.InterNetwork, 548, true)]
    [InlineData(ProbeType.Mtu, AddressFamily.InterNetwork, 8_972, true)]
    [InlineData(ProbeType.Mtu, AddressFamily.InterNetwork, 8_973, false)]
    [InlineData(ProbeType.Mtu, AddressFamily.InterNetworkV6, 1_231, false)]
    [InlineData(ProbeType.Mtu, AddressFamily.InterNetworkV6, 1_232, true)]
    [InlineData(ProbeType.Mtu, AddressFamily.InterNetworkV6, 8_952, true)]
    [InlineData(ProbeType.Mtu, AddressFamily.InterNetworkV6, 8_953, false)]
    [InlineData(ProbeType.MtuAck, AddressFamily.InterNetwork, 72, true)]
    [InlineData(ProbeType.MtuAck, AddressFamily.InterNetwork, 73, false)]
    [InlineData(ProbeType.Echo, AddressFamily.Unix, 72, false)]
    public void ProbeLimits_IsValidLength_FamilyBoundaries(ProbeType type, AddressFamily family, int length, bool valid)
    {
        ProbeLimits.IsValidLength(type, family, length).Should().Be(valid);
    }

    [Fact]
    public void ProbeLimits_OnWireAndLargeProbe_AddHeadersAndClamp()
    {
        ProbeLimits.OnWireBytes(1_472, AddressFamily.InterNetwork).Should().Be(1_500);
        ProbeLimits.OnWireBytes(1_452, AddressFamily.InterNetworkV6).Should().Be(1_500);
        ProbeLimits.LargeProbeFor(AddressFamily.InterNetwork).Should().Be(1_300);
        ProbeLimits.LargeProbeFor(AddressFamily.InterNetworkV6).Should().Be(1_300);
    }
}
