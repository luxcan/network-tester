using System.Text.Json;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Findings;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Verdicts;
using static NetworkTester.Domain.Tests.Support.Summaries;

namespace NetworkTester.Domain.Tests.Runs;

public class RunTests
{
    [Fact]
    public void JsonRoundTrip_WithBadgesFindingsVerdict()
    {
        var peerId = new DeviceId(Guid.Parse("6F9619FF-8B86-D011-B42D-00C04FC964FF"));
        var startedBy = new ReportedUser("a.lee", Local);
        var plan = ProfilePlanner.Plan(new RunRequest(peerId, ProfileKind.Latency, null, null, null, startedBy), Local, Peer, LinkSettings.DefaultFor(peerId));
        var latency = LatencyResult();
        var run = new Run
        {
            Id = new RunId(Guid.Parse("0B5E9A4C-1D2F-4E3A-9B8C-7D6E5F4A3B2C")),
            PeerId = peerId,
            Profile = ProfileKind.Latency,
            Plan = plan,
            Granted = [.. plan.Phases.SelectMany(p => p.Specs)],
            ProtocolVersion = 1,
            StartedUtc = Start,
            EndedUtc = Start + TimeSpan.FromMinutes(1),
            StartedBy = startedBy,
            Outcome = RunOutcome.Completed,
            Phases = [],
            Summary = new RunSummary { Latency = latency, Connect = Connect() },
            Badges = [new TrustBadge(BadgeKind.ScheduleDrift, Level.Amber, "Schedule drift: 4 % sent late", BadgeSide.Local)],
            Findings = [new Finding(FindingCode.CallsVerdict, Level.Green, "Good for calls when idle: p95 14.1 ms, 1 of 2,900 lost, no gap over 20 ms.")],
            ThresholdsUsed = CallsThresholds.Provisional,
            Verdict = CallsVerdictEvaluator.Evaluate(latency, CallsThresholds.Provisional, ProfileKind.Latency, Local, Peer),
            IsInitiator = true,
        };

        var copy = JsonSerializer.Deserialize<Run>(JsonSerializer.Serialize(run))!;

        copy.Should().BeEquivalentTo(run);
        copy.Verdict!.Level.Should().Be(Level.Green);
        copy.ThresholdsUsed.Should().Be(CallsThresholds.Provisional);
    }

    [Fact]
    public void NewRun_HasNoBadgesFindingsOrVerdict()
    {
        var peerId = new DeviceId(Guid.NewGuid());
        var startedBy = new ReportedUser("a.lee", Local);
        var run = new Run
        {
            Id = new RunId(Guid.NewGuid()),
            PeerId = peerId,
            Profile = ProfileKind.QuickCheck,
            Plan = ProfilePlanner.Plan(new RunRequest(peerId, ProfileKind.QuickCheck, null, null, null, startedBy), Local, Peer, LinkSettings.DefaultFor(peerId)),
            Granted = [],
            ProtocolVersion = 1,
            StartedUtc = Start,
            StartedBy = startedBy,
            Outcome = RunOutcome.Pending,
            Phases = [],
            IsInitiator = true,
        };

        run.Badges.Should().BeEmpty();
        run.Findings.Should().BeEmpty();
        run.ThresholdsUsed.Should().BeNull();
        run.Verdict.Should().BeNull();
    }
}
