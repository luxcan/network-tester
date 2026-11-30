using System.Buffers.Binary;
using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.Platform.Windows.Network;

namespace NetworkTester.Engine.Tests.PlatformWindows.Network;

/// <summary>Windows' network cost (PRP 14): a smoke test of the COM call and the pure parts around it.</summary>
public sealed class NetworkCostInfoTests
{
    [Fact]
    public void NetworkCostInfo_Loopback_IsNotMetered()
    {
        var cost = new NetworkCostInfo(NullLogger<NetworkCostInfo>.Instance);

        var act = () => cost.IsMetered(IPAddress.Loopback);

        act.Should().NotThrow("any COM failure answers false and is logged (G11)");
        cost.IsMetered(IPAddress.Loopback).Should().BeFalse("the loopback route is never metered");
        cost.IsMetered(IPAddress.IPv6Loopback).Should().BeFalse();
    }

    [Theory]
    [InlineData(0x1u, false)]
    [InlineData(0x2u, true)]
    [InlineData(0x4u, true)]
    [InlineData(0x10001u, true)]
    [InlineData(0x40001u, true)]
    [InlineData(0x0u, false)]
    public void NetworkCostInfo_CostFlags_MeteredUnlessUnrestrictedAlone(uint cost, bool metered) =>
        NetworkCostInfo.IsMeteredCost(cost).Should().Be(metered);

    [Fact]
    public void NetworkCostInfo_SockAddr_IsSockAddrInIn128Bytes()
    {
        var bytes = NetworkCostInfo.SockAddr(IPAddress.Parse("10.20.0.5"));

        bytes.Should().HaveCount(128);
        BinaryPrimitives.ReadUInt16LittleEndian(bytes).Should().Be(2, "AF_INET");
        bytes[4..8].Should().Equal(10, 20, 0, 5);
        BinaryPrimitives.ReadUInt16LittleEndian(NetworkCostInfo.SockAddr(IPAddress.IPv6Loopback)).Should().Be(23, "AF_INET6");
    }
}
