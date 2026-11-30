using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Tests.Support.Loopback;
using NetworkTester.Engine.Tests.Timing;
using NetworkTester.Tests.Shared;
using Xunit.Abstractions;

namespace NetworkTester.Engine.Tests.Runners.PathMtu;

/// <summary>G10: Find MTU looks like abuse to an IDS, so both devices log it (two loopback engines, the REAL plug-ins).</summary>
[Collection(MeasurementModeCollection.Name)]
public sealed class PathMtuActivityTests(ITestOutputHelper output)
{
    [Fact]
    public async Task FindMtuRun_WritesOneActivityRowPerDevice()
    {
        await using var pair = await LoopbackPair.StartAsync(new LoopbackOptions { Runners = [], Responders = [] });
        var request = new RunRequest(pair.Responder.Id, ProfileKind.CommissionLink, null, 5, TimeSpan.FromSeconds(5), new ReportedUser("a.lee", pair.Initiator.Name));

        var session = await AsyncAssert.CompletesAsync(pair.Initiator.Coordinator.StartPlannedAsync(request, FindMtuOnly, CancellationToken.None));
        var run = await AsyncAssert.CompletesAsync(session.Completion, TimeSpan.FromSeconds(60));
        var responderRow = await AsyncAssert.CompletesAsync(pair.Responder.Activity.WaitForAsync(e => e.Kind == ActivityKind.FindMtu));

        output.WriteLine($"{run.Outcome.DisplayText}; {responderRow.OutcomeText}");
        run.Outcome.State.Should().Be(RunState.Completed);
        var initiatorRows = pair.Initiator.Activity.Entries.Where(e => e.Kind == ActivityKind.FindMtu).ToList();
        initiatorRows.Should().ContainSingle("one row per run, not one per direction");
        pair.Responder.Activity.Entries.Where(e => e.Kind == ActivityKind.FindMtu).Should().ContainSingle();
        foreach (var row in new[] { initiatorRows[0], responderRow })
        {
            row.DevicesText.Should().Be("HQ ↔ Branch-02", "the pair, initiator first on both devices");
            row.StartedByText.Should().Be("a.lee on HQ");
            row.EventText.Should().Be("Find MTU");
            row.GrantedText.Should().Be("both directions");
            row.OutcomeText.Should().Be("Path MTU 1,500 B both ways", "loopback carries every size (G8)");
            row.RunId.Should().Be(run.Id);
        }

        run.Summary.Mtu!.SmallerPathMtu.Should().Be(1500);
        run.Phases.Single(p => p.Kind == PhaseKind.FindMtu).ValueText.Should().Be("1,500 B");
    }

    /// <summary>Commission link's plan with only its Find MTU phase (and the bookends), through the same admission.</summary>
    private static RunPlan FindMtuOnly(RunPlan plan) => plan with
    {
        Phases = [.. plan.Phases.Where(p => p.Kind is PhaseKind.Connecting or PhaseKind.FindMtu or PhaseKind.Saving)],
    };
}
