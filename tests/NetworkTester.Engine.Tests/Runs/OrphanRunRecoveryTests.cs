using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Protocol;

namespace NetworkTester.Engine.Tests.Runs;

public sealed class OrphanRunRecoveryTests
{
    private static readonly DateTimeOffset s_now = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);
    private readonly FakeTimeProvider _time = new(s_now);
    private readonly InMemoryRunStore _runs = new();
    private readonly FakeActivityLog _activity = new();
    private readonly FakeDeviceStore _devices = new();

    [Fact]
    public async Task OrphanRunRecovery_RunningRowAfterAppClose_FailedAppClosedAt()
    {
        var run = await RunningAsync(new DateTimeOffset(2026, 1, 15, 9, 14, 0, TimeSpan.Zero));

        var count = await Recovery(uptime: TimeSpan.FromHours(2)).RecoverAsync(CancellationToken.None);

        count.Should().Be(1);
        var stored = (await _runs.GetAsync(run.Id, CancellationToken.None))!;
        stored.Outcome.DisplayText.Should().Be("Failed: app closed at 09:14");
        stored.EndedUtc.Should().NotBeNull();
        var row = _activity.Entries.Should().ContainSingle().Subject;
        row.Kind.Should().Be(ActivityKind.Test);
        row.OutcomeText.Should().Be("Failed: app closed at 09:14");
        row.DevicesText.Should().Be("HQ ↔ Branch-02");
        row.OutcomeTone.Should().Be(OutcomeTone.Error);
    }

    [Fact]
    public async Task OrphanRunRecovery_RunningRowBeforeBoot_FailedPcRestartedAt()
    {
        var run = await RunningAsync(new DateTimeOffset(2026, 1, 15, 7, 30, 0, TimeSpan.Zero));

        await Recovery(uptime: TimeSpan.FromMinutes(122)).RecoverAsync(CancellationToken.None);

        (await _runs.GetAsync(run.Id, CancellationToken.None))!.Outcome.DisplayText.Should().Be("Failed: PC restarted at 07:58");
    }

    [Fact]
    public async Task OrphanRunRecovery_EndedRuns_AreLeftAlone()
    {
        var run = await RunningAsync(s_now.AddMinutes(-5));
        await _runs.SaveAsync(run with { Outcome = RunOutcome.Completed, EndedUtc = s_now }, CancellationToken.None);

        (await Recovery(TimeSpan.FromHours(1)).RecoverAsync(CancellationToken.None)).Should().Be(0);
        _activity.Entries.Should().BeEmpty();
    }

    private OrphanRunRecovery Recovery(TimeSpan uptime) =>
        new(_runs, _activity, _devices, _time, NullLogger<OrphanRunRecovery>.Instance, () => uptime);

    private async Task<Run> RunningAsync(DateTimeOffset started)
    {
        var local = new LocalDevice(DeviceId.New(), "HQ", "hq.example.lan", "10.20.0.4", null, 47200, 47201);
        await _devices.SaveLocalAsync(local, CancellationToken.None);
        var peer = new PeerDevice(DeviceId.New(), "Branch-02", "branch02.example.lan", "branch02.example.lan", "10.20.0.5", default, "1.0.0", 1,
            started, "a.lee", DialDirections.Both, false, null, null, null);
        await _devices.UpsertPeerAsync(peer, CancellationToken.None);
        var request = new RunRequest(peer.Id, ProfileKind.QuickCheck, null, null, null, new ReportedUser("a.lee", "HQ"));
        var plan = ProfilePlanner.Plan(request, "HQ", "Branch-02", LinkSettings.DefaultFor(peer.Id));
        var run = new Run
        {
            Id = RunId.New(),
            PeerId = peer.Id,
            Profile = ProfileKind.QuickCheck,
            Plan = plan,
            Granted = [],
            ProtocolVersion = ProtocolVersions.Max,
            StartedUtc = started,
            StartedBy = request.StartedBy,
            Outcome = RunOutcome.Running,
            Phases = PhaseProgress.FromPlan(plan),
            IsInitiator = true,
        };
        await _runs.CreateAsync(run, CancellationToken.None);
        return run;
    }
}
