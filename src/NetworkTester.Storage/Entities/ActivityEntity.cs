using NetworkTester.Domain.Activity;

namespace NetworkTester.Storage.Entities;

/// <summary>A row of <c>Activity</c>; texts are composed by the writer.</summary>
public sealed class ActivityEntity
{
    public long Id { get; set; }

    public long UtcTicks { get; set; }

    public ActivityKind Kind { get; set; }

    public string EventText { get; set; } = string.Empty;

    public string DevicesText { get; set; } = string.Empty;

    public string StartedByText { get; set; } = string.Empty;

    public string GrantedText { get; set; } = string.Empty;

    public long? VolumeBytes { get; set; }

    public string OutcomeText { get; set; } = string.Empty;

    public OutcomeTone OutcomeTone { get; set; }

    public Guid? RunId { get; set; }

    public Guid? PeerId { get; set; }
}
