using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;

namespace NetworkTester.Storage.Entities;

/// <summary>
/// A row of <c>Runs</c>. The JSON columns hold the Domain records; the summary columns (RttP50Us … TrustLevel) are
/// copies for list queries that need no JSON.
/// </summary>
public sealed class RunEntity
{
    public Guid Id { get; set; }

    public Guid PeerId { get; set; }

    public ProfileKind Profile { get; set; }

    public bool IsInitiator { get; set; }

    /// <summary>The requested specs as the plan listed them (redundant with <see cref="PlanJson"/>).</summary>
    public string SpecJson { get; set; } = string.Empty;

    public string GrantedJson { get; set; } = string.Empty;

    public string PlanJson { get; set; } = string.Empty;

    public int ProtocolVersion { get; set; }

    public RunState State { get; set; }

    public string OutcomeJson { get; set; } = string.Empty;

    public long StartedUtcTicks { get; set; }

    public long? EndedUtcTicks { get; set; }

    public string StartedByUser { get; set; } = string.Empty;

    public string StartedByDevice { get; set; } = string.Empty;

    public string SummaryJson { get; set; } = string.Empty;

    public string BadgesJson { get; set; } = string.Empty;

    public string FindingsJson { get; set; } = string.Empty;

    public string? ThresholdsJson { get; set; }

    public string? VerdictJson { get; set; }

    public string PhasesJson { get; set; } = string.Empty;

    /// <summary>Both ends' clock status and this device's time steps during the run (PRP 12); null for a run saved before it.</summary>
    public string? ClockJson { get; set; }

    public string? Label { get; set; }

    public string? Notes { get; set; }

    public long? RttP50Us { get; set; }

    public long? LossPpm { get; set; }

    public long? JitterUs { get; set; }

    public double? ForwardMbps { get; set; }

    public double? ReverseMbps { get; set; }

    public Level TrustLevel { get; set; }
}
