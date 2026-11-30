using NetworkTester.Domain.Findings;
using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Engine.Runs;

/// <summary>
/// The ONLY way a <see cref="RunSnapshot"/> is made: the live session calls it with its in-memory lists, the stored-run
/// query with the decoded chunks and the stored run, so live and stored show the same thing. Everything that differs
/// between "running" and "ended" is derived from the run itself (an ended run's elapsed time is its end minus its
/// start; its findings are the stored ones).
/// </summary>
internal static class RunSnapshotBuilder
{
    public static RunSnapshot Build(
        Run run,
        string localName,
        string peerName,
        string setupText,
        IReadOnlyList<SecondInterval> seconds,
        IReadOnlyList<LoadedSpan> loadedSpans,
        IReadOnlyList<ThroughputInterval> throughput,
        IReadOnlyList<HostMetricsSample> localHost,
        IReadOnlyList<HostMetricsSample> peerHost,
        IReadOnlyList<Finding> liveFindings,
        bool isLive,
        TimeSpan elapsed)
    {
        ArgumentNullException.ThrowIfNull(run);
        var ended = run.EndedUtc is not null;
        var shownElapsed = ended ? Max(run.EndedUtc!.Value - run.StartedUtc, TimeSpan.Zero) : Max(elapsed, TimeSpan.Zero);
        var estimated = run.Plan.EstimatedTotal;
        var fraction = run.Outcome.State == RunState.Completed
            ? 1.0
            : estimated > TimeSpan.Zero ? Math.Min(1.0, shownElapsed / estimated) : 0.0;
        var pair = run.IsInitiator ? DisplayText.Pair(localName, peerName) : DisplayText.Pair(peerName, localName);
        return new RunSnapshot(
            run.Id,
            run.Profile,
            pair,
            setupText,
            run.Outcome,
            run.StartedUtc,
            run.PeerId,
            peerName,
            localName,
            run.Label,
            run.Notes,
            RequestOf(run),
            shownElapsed,
            estimated,
            fraction,
            [.. run.Phases],
            ended ? [.. run.Findings] : [.. liveFindings],
            CoverageLine.NotTested(run.Profile),
            [.. seconds],
            [.. loadedSpans],
            [.. throughput],
            [.. localHost],
            [.. peerHost],
            run.Summary,
            isLive);
    }

    /// <summary>The request as the plan holds it: "Run again" and the chosen-rate line need no second store read.</summary>
    public static RunRequest RequestOf(Run run)
    {
        ArgumentNullException.ThrowIfNull(run);
        TimeSpan? latency = run.Profile is ProfileKind.Latency or ProfileKind.CommissionLink
            && run.Plan.Phases.FirstOrDefault(p => p.Kind == PhaseKind.Latency)?.Specs.OfType<UdpEchoSpec>().FirstOrDefault() is { } echo
                ? echo.Duration
                : null;
        var throughput = run.Profile is ProfileKind.Throughput or ProfileKind.CommissionLink
            ? run.Plan.Phases.SelectMany(p => p.Specs).OfType<TcpThroughputSpec>().FirstOrDefault()
            : null;
        return new RunRequest(run.PeerId, run.Profile, latency, throughput?.RateMbps, throughput?.DurationPerDirection, run.StartedBy);
    }

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;
}
