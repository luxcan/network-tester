using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Throughput;
using static NetworkTester.Domain.Tests.Support.Summaries;

namespace NetworkTester.Domain.Tests.Runs;

public class RunListItemTests
{
    private static Run NewRun(ProfileKind profile, RunSummary summary, RunOutcome outcome, IReadOnlyList<TrustBadge>? badges = null)
    {
        var peerId = new DeviceId(Guid.Parse("6F9619FF-8B86-D011-B42D-00C04FC964FF"));
        var startedBy = new ReportedUser("a.lee", Local);
        return new Run
        {
            Id = new RunId(Guid.Parse("0B5E9A4C-1D2F-4E3A-9B8C-7D6E5F4A3B2C")),
            PeerId = peerId,
            Profile = profile,
            Plan = ProfilePlanner.Plan(new RunRequest(peerId, profile, null, null, null, startedBy), Local, Peer, LinkSettings.DefaultFor(peerId)),
            Granted = [],
            ProtocolVersion = 1,
            StartedUtc = Start,
            StartedBy = startedBy,
            Outcome = outcome,
            Phases = [],
            Summary = summary,
            Badges = badges ?? [],
            IsInitiator = true,
        };
    }

    [Fact]
    public void From_CommissionLink_ComposesMockupSummary()
    {
        var summary = new RunSummary
        {
            Latency = LatencyResult() with { SmallLoss = Loss(lost: 0) },
            Throughput = ThroughputResult() with
            {
                Forward = Direction(TestDirection.InitiatorToResponder, 482),
                Reverse = Direction(TestDirection.ResponderToInitiator, 471),
            },
            UnderLoad = UnderLoad(forwardIncrease: 6, reverseIncrease: 5.8),
        };

        var item = RunListItem.From(NewRun(ProfileKind.CommissionLink, summary, RunOutcome.Completed));

        item.ProfileText.Should().Be("Commission link");
        item.SummaryText.Should().Be("12.4 ms p50 · 0 % loss · 482 / 471 Mbit/s · +6 ms under load");
        item.TrustText.Should().Be("All green");
        item.TrustLevel.Should().Be(Level.Green);
        item.StartedByText.Should().Be("a.lee (reported by " + Local + ")");
        item.OutcomeText.Should().Be("Completed");
        item.OutcomeLevel.Should().Be(Level.Green);
    }

    [Fact]
    public void From_StoppedRunWithAmberBadge_UsesOutcomeAndWorstBadge()
    {
        var badge = new TrustBadge(BadgeKind.ScheduleDrift, Level.Amber, "Schedule drift: 4 % sent late", BadgeSide.Local);

        var item = RunListItem.From(NewRun(
            ProfileKind.QuickCheck, new RunSummary { Latency = LatencyResult() }, RunOutcome.StoppedByUser("a.lee", TimeSpan.FromSeconds(14)), [badge]));

        item.ProfileText.Should().Be("Quick check");
        item.SummaryText.Should().StartWith("12.4 ms p50 · ");
        item.TrustText.Should().Be(badge.Text);
        item.TrustLevel.Should().Be(Level.Amber);
        item.OutcomeText.Should().Be("Stopped by a.lee at 0:14 · partial");
        item.OutcomeLevel.Should().Be(Level.Amber);
    }

    [Fact]
    public void From_NoSummary_ShowsDash()
    {
        RunListItem.From(NewRun(ProfileKind.Throughput, RunSummary.Empty, RunOutcome.Failed("app closed at 09:14")))
            .SummaryText.Should().Be(DisplayText.Dash);
    }

    [Fact]
    public void From_OneThroughputDirection_ShowsSingleRate()
    {
        var summary = new RunSummary { Throughput = new ThroughputSummary(Direction(TestDirection.InitiatorToResponder, 95), null) };

        RunListItem.From(NewRun(ProfileKind.Throughput, summary, RunOutcome.Completed)).SummaryText.Should().Be("95 Mbit/s");
    }
}
