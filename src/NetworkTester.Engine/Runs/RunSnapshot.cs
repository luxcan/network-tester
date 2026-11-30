using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Findings;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;

namespace NetworkTester.Engine.Runs;

/// <summary>
/// The Run detail view of a run, live or stored: the SAME shape from both (made only by <c>RunSnapshotBuilder</c>).
/// Lists are never mutated after publish; never a ValueTuple (WPF cannot bind its fields).
/// </summary>
public sealed record RunSnapshot(
    RunId Id,
    ProfileKind Profile,
    string PairText,
    string SetupText,
    RunOutcome Outcome,
    DateTimeOffset StartedUtc,
    DeviceId PeerId,
    string PeerName,
    string LocalName,
    string? Label,
    string? Notes,
    RunRequest Request,
    TimeSpan Elapsed,
    TimeSpan? EstimatedTotal,
    double ProgressFraction,
    IReadOnlyList<PhaseProgress> Phases,
    IReadOnlyList<Finding> Findings,
    string NotTestedLine,
    IReadOnlyList<SecondInterval> RttSeconds,
    IReadOnlyList<LoadedSpan> LoadedSpans,
    IReadOnlyList<ThroughputInterval> ThroughputSeconds,
    IReadOnlyList<HostMetricsSample> LocalHost,
    IReadOnlyList<HostMetricsSample> PeerHost,
    RunSummary Summary,
    bool IsLive);
