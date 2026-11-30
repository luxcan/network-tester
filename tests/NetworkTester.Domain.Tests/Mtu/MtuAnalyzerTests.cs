using NetworkTester.Domain.Mtu;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Domain.Tests.Mtu;

public class MtuAnalyzerTests
{
    private const TestDirection Forward = TestDirection.InitiatorToResponder;
    private const TestDirection Reverse = TestDirection.ResponderToInitiator;

    private static MtuProbeResult Acked(TestDirection direction, int size) => new(direction, size, 1, true, false, false, false);

    private static MtuProbeResult Lost(TestDirection direction, int size, int attempt = 1) => new(direction, size, attempt, false, false, false, false);

    private static MtuProbeResult Refused(TestDirection direction, int size) => new(direction, size, 1, false, true, false, false);

    private static MtuProbeResult NoDf(bool acked) => new(Forward, 1472, 1, acked, false, false, true);

    [Fact]
    public void Largest1372_PathMtu1400_Overhead100()
    {
        MtuProbeResult[] results = [Acked(Forward, 1010), Lost(Forward, 1472), Acked(Forward, 1372), Acked(Reverse, 1372)];

        var summary = MtuAnalyzer.Analyze(results, IpVersion.IPv4, null);

        summary.ForwardLargestPayload.Should().Be(1372);
        summary.ForwardPathMtu.Should().Be(1400);
        summary.SmallerPathMtu.Should().Be(1400);
        summary.OverheadGuessBytes.Should().Be(100);
        summary.BothPassLargeProbe.Should().BeTrue();
    }

    [Fact]
    public void IPv6_Adds48()
    {
        var summary = MtuAnalyzer.Analyze([Acked(Forward, 1452), Acked(Reverse, 1452)], IpVersion.IPv6, null);

        summary.ForwardPathMtu.Should().Be(1500);
        summary.OverheadGuessBytes.Should().BeNull();
    }

    [Fact]
    public void LocalMessageSizeAfterLoss_IcmpReturned()
    {
        MtuProbeResult[] results = [Acked(Forward, 1010), Lost(Forward, 1472), Lost(Forward, 1472, 2), Refused(Forward, 1400), Acked(Forward, 1300)];

        var summary = MtuAnalyzer.Analyze(results, IpVersion.IPv4, null);

        summary.IcmpReturnedForward.Should().BeTrue();
        summary.LocalPmtuCacheBytes.Should().Be(1427);
        MtuAnalyzer.Analyze(results, IpVersion.IPv4, 1420).LocalPmtuCacheBytes.Should().Be(1420);
    }

    [Fact]
    public void LossWithoutLocalError_Blackholed()
    {
        var summary = MtuAnalyzer.Analyze([Acked(Forward, 1010), Lost(Forward, 1472), Acked(Forward, 1241)], IpVersion.IPv4, null);

        summary.IcmpReturnedForward.Should().BeFalse();
        summary.IcmpReturnedReverse.Should().BeNull();
        summary.LocalPmtuCacheBytes.Should().BeNull();
    }

    [Fact]
    public void NothingLost_IcmpUnknown()
    {
        MtuAnalyzer.Analyze([Acked(Forward, 1472)], IpVersion.IPv4, null).IcmpReturnedForward.Should().BeNull();
    }

    [Fact]
    public void AsymmetricDirections()
    {
        var summary = MtuAnalyzer.Analyze([Acked(Forward, 1372), Acked(Reverse, 1472), Lost(Forward, 1472)], IpVersion.IPv4, null);

        summary.ForwardPathMtu.Should().Be(1400);
        summary.ReversePathMtu.Should().Be(1500);
        summary.SmallerPathMtu.Should().Be(1400);
    }

    [Fact]
    public void FloorFails_PathMtuNull()
    {
        var summary = MtuAnalyzer.Analyze([Lost(Forward, 548), Lost(Forward, 548, 2), Lost(Forward, 548, 3), Acked(Reverse, 1472)], IpVersion.IPv4, null);

        summary.ForwardPathMtu.Should().BeNull();
        summary.ForwardLargestPayload.Should().BeNull();
        summary.SmallerPathMtu.Should().BeNull();
        summary.BothPassLargeProbe.Should().BeFalse();
    }

    [Fact]
    public void NoDfProbe_SetsFragmentsPass()
    {
        MtuAnalyzer.Analyze([Acked(Forward, 1472), NoDf(true)], IpVersion.IPv4, null).FragmentsPass.Should().BeTrue();
        MtuAnalyzer.Analyze([Acked(Forward, 1472), NoDf(false)], IpVersion.IPv4, null).FragmentsPass.Should().BeFalse();
        MtuAnalyzer.Analyze([Acked(Forward, 1472)], IpVersion.IPv4, null).FragmentsPass.Should().BeNull();
        MtuAnalyzer.Analyze([Lost(Forward, 1300), NoDf(true)], IpVersion.IPv4, null).ForwardPathMtu.Should().BeNull();
    }

    [Fact]
    public void BothPassLargeProbe_At1328()
    {
        MtuAnalyzer.Analyze([Acked(Forward, 1300), Acked(Reverse, 1400)], IpVersion.IPv4, null).BothPassLargeProbe.Should().BeTrue();
        MtuAnalyzer.Analyze([Acked(Forward, 1299), Acked(Reverse, 1400)], IpVersion.IPv4, null).BothPassLargeProbe.Should().BeFalse();
        MtuAnalyzer.Analyze([Acked(Forward, 1299), Acked(Reverse, 1400)], IpVersion.IPv4, null).SmallerPathMtu.Should().Be(1327);
    }
}
