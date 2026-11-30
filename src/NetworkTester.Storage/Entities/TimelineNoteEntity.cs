namespace NetworkTester.Storage.Entities;

/// <summary>A row of <c>TimelineNotes</c>.</summary>
public sealed class TimelineNoteEntity
{
    public long Id { get; set; }

    public Guid PeerId { get; set; }

    public long AtUtcTicks { get; set; }

    public long? EndUtcTicks { get; set; }

    public string Text { get; set; } = string.Empty;

    public string CreatedBy { get; set; } = string.Empty;
}
