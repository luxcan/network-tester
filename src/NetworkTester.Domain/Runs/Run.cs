using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Clock;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Findings;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Verdicts;

namespace NetworkTester.Domain.Runs;

/// <summary>
/// The stored run. Non-positional so later PRPs add <c>init</c> members without breaking callers. Badges, findings
/// and the verdict are computed at test time with <see cref="ThresholdsUsed"/> and never recomputed (PRP 04).
/// </summary>
public sealed record Run
{
    public required RunId Id { get; init; }

    public required DeviceId PeerId { get; init; }

    public required ProfileKind Profile { get; init; }

    public required RunPlan Plan { get; init; }

    public required IReadOnlyList<TestSpec> Granted { get; init; }

    public required int ProtocolVersion { get; init; }

    public required DateTimeOffset StartedUtc { get; init; }

    public DateTimeOffset? EndedUtc { get; init; }

    public required ReportedUser StartedBy { get; init; }

    public required RunOutcome Outcome { get; init; }

    public required IReadOnlyList<PhaseProgress> Phases { get; init; }

    public RunSummary Summary { get; init; } = RunSummary.Empty;

    public IReadOnlyList<TrustBadge> Badges { get; init; } = [];

    public IReadOnlyList<Finding> Findings { get; init; } = [];

    public CallsThresholds? ThresholdsUsed { get; init; }

    public CallsVerdict? Verdict { get; init; }

    public string? Label { get; init; }

    public string? Notes { get; init; }

    public required bool IsInitiator { get; init; }

    /// <summary>This device's clock status when the run was saved (PRP 12); stored, never recomputed.</summary>
    public ClockStatus? LocalClock { get; init; }

    /// <summary>The peer's clock status as this device showed it when the run was saved (PRP 12).</summary>
    public ClockStatus? PeerClock { get; init; }

    /// <summary>Wall-clock steps of this device during the run (M-19): each one is the red "Time step" badge.</summary>
    public IReadOnlyList<TimeStep> TimeSteps { get; init; } = [];
}
