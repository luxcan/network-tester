using NetworkTester.Domain.Devices;

namespace NetworkTester.Engine.Persistence;

public interface ITimelineNoteStore
{
    Task<long> AddAsync(TimelineNote note, CancellationToken ct);

    /// <summary>One modal per concept: the note modal edits too (PRP 19). Keeps the id and CreatedBy.</summary>
    Task UpdateAsync(TimelineNote note, CancellationToken ct);

    Task DeleteAsync(long noteId, CancellationToken ct);

    /// <summary>Notes whose time is in [from, to), oldest first.</summary>
    Task<IReadOnlyList<TimelineNote>> ListAsync(DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct);
}
