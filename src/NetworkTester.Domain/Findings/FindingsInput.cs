using NetworkTester.Domain.Badges;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Verdicts;

namespace NetworkTester.Domain.Findings;

/// <summary>Everything <see cref="FindingsEngine"/> reads, live (so far) or final.</summary>
public sealed record FindingsInput
{
    public required ProfileKind Profile { get; init; }

    public required string LocalName { get; init; }

    public required string PeerName { get; init; }

    /// <summary>Forward (initiator → responder) is named Local → Peer when true, Peer → Local otherwise.</summary>
    public bool LocalIsInitiator { get; init; } = true;

    /// <summary>The summaries so far; a null member is a test that has not run (or that the profile does not run).</summary>
    public required RunSummary Summary { get; init; }

    public required IReadOnlyList<TrustBadge> Badges { get; init; }

    public required IReadOnlyList<PhaseSpan> MeasuringSpans { get; init; }

    public required IReadOnlyList<PhaseKind> CompletedPhases { get; init; }

    public required RunOutcome Outcome { get; init; }

    public required CallsThresholds Thresholds { get; init; }

    public IReadOnlyList<HostMetricsSample> LocalHost { get; init; } = [];

    public IReadOnlyList<HostMetricsSample> PeerHost { get; init; } = [];

    public required int DataPort { get; init; }

    /// <summary>The computing device's zone: wall-clock words in findings are rendered once, in it, and stored.</summary>
    public required TimeZoneInfo TimeZone { get; init; }

    /// <summary>The control dial got TCP refused (P-11).</summary>
    public bool PeerNotRunning { get; init; }

    public bool IsFinal { get; init; }
}
