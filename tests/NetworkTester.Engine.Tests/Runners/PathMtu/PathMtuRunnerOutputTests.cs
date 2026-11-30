using NetworkTester.Domain.Mtu;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runners.PathMtu;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Tests.Support.PathMtu;

namespace NetworkTester.Engine.Tests.Runners.PathMtu;

public sealed class PathMtuRunnerOutputTests
{
    private static readonly DateTimeOffset s_start = new(2026, 11, 29, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ApplyTo_ReverseResultInsideTheSearch_ResponderIsAuthoritative()
    {
        var summary = Reverse(arrived: 1_000).ApplyTo(RunSummary.Empty, Peer(1_400)).Mtu!;

        summary.ReversePathMtu.Should().Be(1_400, "the responder ran the search");
        summary.ReverseLargestPayload.Should().Be(1_372);
        summary.IcmpReturnedReverse.Should().BeFalse();
    }

    [Theory]
    [InlineData(10)]
    [InlineData(547 + 28)]
    [InlineData(1_472 + 28 + 1)]
    public void ApplyTo_ReverseResultOutsideTheGrantedSearch_IgnoredAndOwnStepsStandIn(int pathMtu)
    {
        var summary = Reverse(arrived: 1_000).ApplyTo(RunSummary.Empty, Peer(pathMtu)).Mtu!;

        summary.ReversePathMtu.Should().Be(1_028, "a path MTU the granted search cannot have found is wire garbage");
        summary.ReverseLargestPayload.Should().Be(1_000);
        summary.IcmpReturnedReverse.Should().BeNull("nothing of the implausible Result is used");
    }

    [Fact]
    public void ApplyTo_ReverseFloorFailedAtTheResponder_NotFound()
    {
        var summary = Reverse(arrived: null).ApplyTo(RunSummary.Empty, Peer(null)).Mtu!;

        summary.ReversePathMtu.Should().BeNull("\"not found\" is a result the search can give");
        summary.ReverseLargestPayload.Should().BeNull();
    }

    private static PathMtuRunnerOutput Reverse(int? arrived) => new(
        MtuLoopback.Spec(TestDirection.ResponderToInitiator),
        arrived is { } size ? [new MtuProbeResult(TestDirection.ResponderToInitiator, size, 1, Acked: true, LocalMessageSize: false, IcmpSeen: false, NoDf: false)] : [],
        s_start,
        s_start.AddSeconds(5));

    private static ResponderReport Peer(int? reversePathMtu) => ResponderReport.Empty(TestKind.PathMtu) with
    {
        Mtu = new MtuSummary(IpVersion.IPv4, null, reversePathMtu, null, null, null, null, null, IcmpReturnedReverse: false),
    };
}
