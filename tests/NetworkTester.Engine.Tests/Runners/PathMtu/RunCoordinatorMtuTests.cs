using System.Net.Sockets;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runs;

namespace NetworkTester.Engine.Tests.Runners.PathMtu;

/// <summary>PRP 11 step 7: what the coordinator asks for before a Find MTU TestRequest (G4, P-13).</summary>
public sealed class RunCoordinatorMtuTests
{
    [Fact]
    public void PerTryTimeout_IdleRtt200ms_SetTo600ms()
    {
        RunCoordinator.MtuPerTryTimeout(200).Should().Be(TimeSpan.FromMilliseconds(600), "3 × the idle p50");
    }

    [Fact]
    public void PerTryTimeout_IdleRtt20ms_SetTo300ms()
    {
        RunCoordinator.MtuPerTryTimeout(20).Should().Be(TimeSpan.FromMilliseconds(300), "never below 300 ms");
    }

    [Fact]
    public void PerTryTimeout_NoLatencyPhase_OneSecond()
    {
        RunCoordinator.MtuPerTryTimeout(null).Should().Be(TimeSpan.FromSeconds(1));
        RunCoordinator.MtuPerTryTimeout(double.NaN).Should().Be(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void ForRun_IPv6Connection_UsesTheIPv6Bounds()
    {
        var planned = PathMtuSpec.Default(TestDirection.ResponderToInitiator, IpVersion.IPv4, idleRtt: null);

        var asked = RunCoordinator.ForRun(planned, 200, AddressFamily.InterNetworkV6);

        asked.Should().Be(new PathMtuSpec(TestDirection.ResponderToInitiator, IpVersion.IPv6, 1232, 1452, 3, TimeSpan.FromMilliseconds(600)));
    }

    [Fact]
    public void ForRun_IPv4Connection_KeepsThePlanAndSetsTheTimeout()
    {
        var planned = PathMtuSpec.Default(TestDirection.InitiatorToResponder, IpVersion.IPv4, idleRtt: null);

        var asked = RunCoordinator.ForRun(planned, null, AddressFamily.InterNetwork);

        asked.Should().Be(planned with { PerTryTimeout = TimeSpan.FromSeconds(1) });
    }
}
