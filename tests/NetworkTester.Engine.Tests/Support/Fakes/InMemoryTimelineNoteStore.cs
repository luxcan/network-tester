using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>An in-memory <see cref="ITimelineNoteStore"/>: notes in [from, to), oldest first; an update keeps id and author.</summary>
internal sealed class InMemoryTimelineNoteStore : ITimelineNoteStore
{
    private readonly Lock _lock = new();
    private readonly List<TimelineNote> _notes = [];

    public Task<long> AddAsync(TimelineNote note, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(note);
        lock (_lock)
        {
            var stored = note with { Id = _notes.Count == 0 ? 1 : _notes.Max(n => n.Id) + 1 };
            _notes.Add(stored);
            return Task.FromResult(stored.Id);
        }
    }

    public Task UpdateAsync(TimelineNote note, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(note);
        lock (_lock)
        {
            var index = _notes.FindIndex(n => n.Id == note.Id);
            if (index < 0)
            {
                throw new KeyNotFoundException($"No note {note.Id}.");
            }

            _notes[index] = note with { CreatedBy = _notes[index].CreatedBy };
        }

        return Task.CompletedTask;
    }

    public Task DeleteAsync(long noteId, CancellationToken ct)
    {
        lock (_lock)
        {
            if (_notes.RemoveAll(n => n.Id == noteId) == 0)
            {
                throw new KeyNotFoundException($"No note {noteId}.");
            }
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<TimelineNote>> ListAsync(DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct)
    {
        lock (_lock)
        {
            return Task.FromResult<IReadOnlyList<TimelineNote>>([.. _notes
                .Where(n => n.PeerId == peerId && n.AtUtc >= fromUtc && n.AtUtc < toUtc)
                .OrderBy(n => n.AtUtc)]);
        }
    }
}
