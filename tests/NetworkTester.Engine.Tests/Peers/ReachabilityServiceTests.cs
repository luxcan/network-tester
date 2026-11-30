using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Formatting;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Tests.Support.Loopback;
using NetworkTester.Protocol.Messages;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Peers;

public sealed class ReachabilityServiceTests
{
    private static readonly EngineOptions s_options = new() { ControlPort = 47200, DataPort = 47201 };

    [Fact]
    public async Task ReachabilityService_NoContact_NotYetText()
    {
        await using var pair = await LoopbackPair.StartAsync(new LoopbackOptions { StartEngines = false });

        var info = pair.Initiator.Get<IReachabilityService>().Current;

        info.Text.Should().Be("Not yet: no paired device has reached this one since Network Tester started");
        info.Level.Should().Be(Level.Amber);
        info.CheckText.Should().BeNull();
    }

    [Fact]
    public async Task ReachabilityService_NoDialablePeerOnline_CannotCheckWithReason()
    {
        await using var pair = await LoopbackPair.StartAsync(new LoopbackOptions { StartEngines = false });
        var service = pair.Initiator.Get<IReachabilityService>();

        var info = await service.CheckAsync(CancellationToken.None);

        info.CanCheck.Should().BeFalse();
        info.CannotCheckReason.Should().Be("No paired device that can reach this one is online. Check reachability needs one.");
        info.CheckText.Should().BeNull("no check ran");
    }

    [Fact]
    public async Task ReachabilityService_ControlOnly_PartlyText()
    {
        await using var pair = await LoopbackPair.StartAsync();
        await pair.WaitForPeerLinkAsync();

        // The designated dialler (the lower device id) dialled the link: the other side was reached on its control port only.
        var (dialler, reached) = pair.Initiator.Id.CompareTo(pair.Responder.Id) < 0 ? (pair.Initiator, pair.Responder) : (pair.Responder, pair.Initiator);
        var info = reached.Get<IReachabilityService>().Current;

        info.LastContactUtc.Should().NotBeNull();
        info.Text.Should().Be(
            "Partly · " + dialler.Name + " reached port " + reached.ControlPort + " at " + DisplayText.TimeOfDay(info.LastContactUtc!.Value, TimeZoneInfo.Local)
            + "; the data port " + reached.DataPort + " has not been reached yet");
        info.Level.Should().Be(Level.Amber);
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task ReachabilityService_CheckViaLoopbackPeer_ReportsAllOk()
    {
        await using var pair = await LoopbackPair.StartAsync(new LoopbackOptions { Runners = [], Responders = [] });
        await pair.WaitForPeerLinkAsync();
        var service = pair.Initiator.Get<IReachabilityService>();
        service.Current.CanCheck.Should().BeTrue();

        var info = await AsyncAssert.CompletesAsync(service.CheckAsync(CancellationToken.None), TimeSpan.FromSeconds(30));

        info.CheckText.Should().Be("Branch-02 reached ports " + DisplayText.PortPair(pair.Initiator.ControlPort, pair.Initiator.DataPort) + " just now.");
        info.CheckLevel.Should().Be(Level.Green);
        info.Level.Should().Be(Level.Green, "the check's own TCP connect and UDP echo reached the data port");
        info.Text.Should().Be(
            "Yes · Branch-02 reached ports " + DisplayText.PortPair(pair.Initiator.ControlPort, pair.Initiator.DataPort)
            + " at " + DisplayText.TimeOfDay(info.LastContactUtc!.Value, TimeZoneInfo.Local));
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task ReachabilityDialBack_ServesRequests_WithoutRunOrActivityRows()
    {
        await using var pair = await LoopbackPair.StartAsync(new LoopbackOptions { Runners = [], Responders = [] });
        await pair.WaitForPeerLinkAsync();

        await AsyncAssert.CompletesAsync(pair.Initiator.Get<IReachabilityService>().CheckAsync(CancellationToken.None), TimeSpan.FromSeconds(30));

        pair.Initiator.Runs.Runs.Should().BeEmpty("the served checks write no run copy");
        pair.Responder.Runs.Runs.Should().BeEmpty("the asked device runs its runners without a run");
        pair.Initiator.Activity.Entries.Should().NotContain(e => e.Kind == ActivityKind.Test);
        pair.Responder.Activity.Entries.Should().NotContain(e => e.Kind == ActivityKind.Test);
    }

    [Fact]
    public void ReachabilityService_PeerReportsDataBlocked_DataBlockedText()
    {
        var blocked = ReachabilityService.Judge("Branch-02", s_options, Report(ReachabilityResult.Ok, ReachabilityResult.TimedOut, ReachabilityResult.NoAnswer));
        var udpOnly = ReachabilityService.Judge("Branch-02", s_options, Report(ReachabilityResult.Ok, ReachabilityResult.Ok, ReachabilityResult.NoAnswer));

        blocked.Text.Should().Be("Branch-02 reached port 47200 but not 47201 (TCP and UDP): ask IT to open the data port.");
        blocked.Level.Should().Be(Level.Amber);
        udpOnly.Text.Should().Be("Branch-02 reached port 47200 but not 47201 (UDP): ask IT to open the data port.");
    }

    [Theory]
    [InlineData(ReachabilityResult.Refused)]
    [InlineData(ReachabilityResult.TimedOut)]
    public void ReachabilityService_ControlRefusedOrTimedOut_ControlBlockedText(ReachabilityResult control)
    {
        var result = ReachabilityService.Judge("Branch-02", s_options, Report(control, ReachabilityResult.TimedOut, ReachabilityResult.NoAnswer));

        result.Text.Should().Be("Branch-02 could not reach port 47200: ask IT to open it, or check the line under Managed by.");
        result.Level.Should().Be(Level.Red);
    }

    [Fact]
    public void ReachabilityService_NoReport_DidNotAnswerText()
    {
        var result = ReachabilityService.Judge("Branch-02", s_options, null);

        result.Text.Should().Be("Branch-02 did not answer the check. Try again in a minute.");
        result.Level.Should().Be(Level.Red);
        ReachabilityService.Judge("Branch-02", s_options, Report(ReachabilityResult.Ok, ReachabilityResult.Ok, ReachabilityResult.Ok)).Text
            .Should().Be("Branch-02 reached ports 47200–47201 just now.");
    }

    private static ReachabilityReportBody Report(ReachabilityResult control, ReachabilityResult tcp, ReachabilityResult udp) =>
        new(control, tcp, udp, TestTimes.Start);
}
