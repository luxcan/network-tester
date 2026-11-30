using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;

namespace NetworkTester.Domain.Badges;

/// <summary>Everything <see cref="TrustBadgeEvaluator"/> reads; all of it gathered at test time.</summary>
public sealed record BadgeInputs
{
    public required string LocalName { get; init; }

    public required string PeerName { get; init; }

    public required bool LocalIsInitiator { get; init; }

    public required ProfileKind Profile { get; init; }

    public required RunSummary Summary { get; init; }

    /// <summary>Measuring phases only: Connecting and Saving are excluded.</summary>
    public required IReadOnlyList<PhaseSpan> MeasuringSpans { get; init; }

    public IReadOnlyList<HostMetricsSample> LocalHost { get; init; } = [];

    public IReadOnlyList<HostMetricsSample> PeerHost { get; init; } = [];

    /// <summary>Echo packets with an intended send time.</summary>
    public long PacketsScheduled { get; init; }

    /// <summary>Sent later than max(10 % of the interval, 1 ms) (PRP 09).</summary>
    public long PacketsSentLate { get; init; }

    /// <summary>The self-test floor (PRP 13), ms.</summary>
    public double? InstrumentFloorMs { get; init; }

    public int? LinkSpeedMbps { get; init; }

    /// <summary>The responder reported <c>busy</c> or <c>cpuShort</c> in Progress.</summary>
    public bool ResponderReportedBusy { get; init; }

    public long? ResponderReceived { get; init; }

    public long? InitiatorSent { get; init; }

    /// <summary>Throughput ran but a direction has no sender-side TCP stats.</summary>
    public bool SenderStatsMissing { get; init; }

    public bool TimeStepDuringRun { get; init; }

    public bool WindowWasMinimised { get; init; }

    public bool SessionWasLocked { get; init; }
}
