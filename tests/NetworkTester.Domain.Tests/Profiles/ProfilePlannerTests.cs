using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Domain.Tests.Profiles;

public class ProfilePlannerTests
{
    private const string Local = "HQ";
    private const string Peer = "Branch-02";

    private static readonly LinkSettings s_link800 = new(DeviceId.New(), 800, true, true, false, false, null);

    private static RunRequest Request(
        ProfileKind profile, TimeSpan? latency = null, int? rate = null, TimeSpan? perDirection = null) =>
        new(s_link800.PeerId, profile, latency, rate, perDirection, new ReportedUser("a.lee", Local));

    private static (PhaseKind, string, string, string) Row(PhasePlan phase) =>
        (phase.Kind, phase.DisplayName, phase.ShortName, phase.Detail);

    private static TcpThroughputSpec Throughput(TestDirection direction, int rate, TimeSpan perDirection) =>
        new(direction, rate, perDirection, TimeSpan.FromSeconds(2), 4, 128 * 1024, null);

    [Fact]
    public void Plan_QuickCheck_PhaseListWordForWord()
    {
        var plan = ProfilePlanner.Plan(Request(ProfileKind.QuickCheck), Local, Peer, s_link800);

        plan.Phases.Select(Row).Should().Equal(
            (PhaseKind.Connecting, "Connecting", "Connecting", ""),
            (PhaseKind.ConnectTime, "Connect time", "Connect time", "10 tries"),
            (PhaseKind.Latency, "Latency", "Latency", "30 s at 50 pps · small + large packets"),
            (PhaseKind.Saving, "Saving", "Saving", ""));
        plan.Phases[0].Specs.Should().BeEmpty();
        plan.Phases[1].Specs.Should().Equal(new TcpConnectSpec(10, TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(10)));
        plan.Phases[2].Specs.Should().Equal(UdpEchoSpec.Default(TimeSpan.FromSeconds(30)));
        plan.Phases[3].Specs.Should().BeEmpty();
        plan.Profile.Should().Be(ProfileKind.QuickCheck);
        plan.IsHeavy.Should().BeFalse();
        plan.EstimatedTotal.Should().Be(TimeSpan.FromSeconds(30));
        plan.TotalIsApproximate.Should().BeTrue();
    }

    [Fact]
    public void Plan_Latency90Minutes_DetailReads1h30min()
    {
        var plan = ProfilePlanner.Plan(Request(ProfileKind.Latency, latency: TimeSpan.FromMinutes(90)), Local, Peer, s_link800);

        plan.Phases.Select(phase => phase.Kind).Should().Equal(
            PhaseKind.Connecting, PhaseKind.ConnectTime, PhaseKind.Latency, PhaseKind.Saving);
        plan.Phases[2].Detail.Should().Be("1 h 30 min at 50 pps · small + large packets");
        plan.Phases[2].Specs.Should().Equal(UdpEchoSpec.Default(TimeSpan.FromMinutes(90)));
        plan.EstimatedTotal.Should().Be(TimeSpan.FromMinutes(90));
        plan.TotalIsApproximate.Should().BeFalse();
        plan.IsHeavy.Should().BeFalse();
    }

    [Fact]
    public void Plan_LatencyDefault_IsOneMinute()
    {
        var plan = ProfilePlanner.Plan(Request(ProfileKind.Latency), Local, Peer, s_link800);

        plan.Phases[2].Detail.Should().Be("1 min at 50 pps · small + large packets");
        plan.EstimatedTotal.Should().Be(TimeSpan.FromMinutes(1));
    }

    [Fact]
    public void Plan_Throughput_PhaseListWordForWord()
    {
        var plan = ProfilePlanner.Plan(Request(ProfileKind.Throughput), Local, Peer, s_link800);

        plan.Phases.Select(Row).Should().Equal(
            (PhaseKind.Connecting, "Connecting", "Connecting", ""),
            (PhaseKind.ThroughputForward, "Throughput HQ → Branch-02", "HQ → Branch-02", "2 s warm-up + 10 s, 4 streams"),
            (PhaseKind.ThroughputReverse, "Throughput Branch-02 → HQ", "Branch-02 → HQ", "2 s warm-up + 10 s, 4 streams"),
            (PhaseKind.Saving, "Saving", "Saving", ""));
        plan.Phases[1].Specs.Should().Equal(Throughput(TestDirection.InitiatorToResponder, 400, TimeSpan.FromSeconds(10)));
        plan.Phases[2].Specs.Should().Equal(Throughput(TestDirection.ResponderToInitiator, 400, TimeSpan.FromSeconds(10)));
        plan.Phases.Should().OnlyContain(phase => !phase.Concurrent);
        plan.IsHeavy.Should().BeTrue();
        plan.EstimatedTotal.Should().Be(TimeSpan.FromSeconds(24));
        plan.TotalIsApproximate.Should().BeFalse();
    }

    [Fact]
    public void Plan_CommissionLink_PhaseListWordForWord()
    {
        var plan = ProfilePlanner.Plan(Request(ProfileKind.CommissionLink, rate: 300), Local, Peer, s_link800);

        plan.Phases.Select(Row).Should().Equal(
            (PhaseKind.Connecting, "Connecting", "Connecting", ""),
            (PhaseKind.ConnectTime, "Connect time", "Connect time", "10 tries"),
            (PhaseKind.Latency, "Latency", "Latency", "1 min at 50 pps · small + large packets"),
            (PhaseKind.FindMtu, "Find MTU", "Find MTU", "both directions"),
            (PhaseKind.ThroughputForward, "Throughput HQ → Branch-02 (with latency)", "HQ → Branch-02", "2 s warm-up + 10 s"),
            (PhaseKind.ThroughputReverse, "Throughput Branch-02 → HQ (with latency)", "Branch-02 → HQ", "2 s warm-up + 10 s"),
            (PhaseKind.LatencyAfterLoad, "Latency after load", "Latency after load", "5 s"),
            (PhaseKind.Saving, "Saving", "Saving", ""));

        var findMtu = plan.Phases[3];
        findMtu.Concurrent.Should().BeFalse();
        findMtu.Specs.Should().Equal(
            PathMtuSpec.Default(TestDirection.InitiatorToResponder, IpVersion.IPv4, null),
            PathMtuSpec.Default(TestDirection.ResponderToInitiator, IpVersion.IPv4, null));

        var loadedEcho = new UdpEchoSpec(20, 72, 1300, 0, TimeSpan.FromSeconds(12), 5, TimeSpan.FromSeconds(3), ProbeSchedule.Fixed, 0, true);
        plan.Phases[4].Concurrent.Should().BeTrue();
        plan.Phases[4].Specs.Should().Equal(Throughput(TestDirection.InitiatorToResponder, 300, TimeSpan.FromSeconds(10)), loadedEcho);
        plan.Phases[5].Concurrent.Should().BeTrue();
        plan.Phases[5].Specs.Should().Equal(Throughput(TestDirection.ResponderToInitiator, 300, TimeSpan.FromSeconds(10)), loadedEcho);

        plan.Phases[6].Specs.Should().Equal(loadedEcho with { Duration = TimeSpan.FromSeconds(5), MeasureUnderLoad = false });
        plan.IsHeavy.Should().BeTrue();
        plan.EstimatedTotal.Should().Be(TimeSpan.FromSeconds(104));
        plan.TotalIsApproximate.Should().BeTrue();
    }

    [Fact]
    public void EstimateTotal_CommissionDefaults_Is1min44s()
    {
        var total = ProfilePlanner.EstimateTotal(ProfileKind.CommissionLink, TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(10));

        total.Should().Be(TimeSpan.FromSeconds(104));
        DisplayText.Duration(total).Should().Be("1 min 44 s");
    }

    [Theory]
    [InlineData(ProfileKind.Monitoring)]
    [InlineData(ProfileKind.SelfTest)]
    public void Plan_Monitoring_Throws(ProfileKind profile)
    {
        var plan = () => ProfilePlanner.Plan(Request(profile), Local, Peer, s_link800);

        plan.Should().Throw<ArgumentOutOfRangeException>();
        ProfilePlanner.IsUserProfile(profile).Should().BeFalse();
    }

    [Fact]
    public void Plan_RateAboveLink_ThrowsWithValidatorMessage()
    {
        var plan = () => ProfilePlanner.Plan(Request(ProfileKind.Throughput, rate: 801), Local, Peer, s_link800);

        plan.Should().Throw<ArgumentException>()
            .WithMessage("Enter 1 to 800 Mbit/s (the link speed set in Edit device).*");
    }
}
