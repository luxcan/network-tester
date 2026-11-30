using Microsoft.EntityFrameworkCore;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Persistence;
using NetworkTester.Storage.Entities;

namespace NetworkTester.Storage.Stores;

/// <summary>Notes on a link's timeline; never deleted by retention.</summary>
public sealed class TimelineNoteStore(IDbContextFactory<NetworkTesterDbContext> contexts) : ITimelineNoteStore
{
    public async Task<long> AddAsync(TimelineNote note, CancellationToken ct)
    {
        Validate(note);
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var row = new TimelineNoteEntity
        {
            PeerId = note.PeerId.Value,
            AtUtcTicks = note.AtUtc.UtcTicks,
            EndUtcTicks = note.EndUtc?.UtcTicks,
            Text = note.Text,
            CreatedBy = note.CreatedBy,
        };
        context.TimelineNotes.Add(row);
        await context.SaveChangesAsync(ct).ConfigureAwait(false);
        return row.Id;
    }

    /// <summary>Changes the time, end and text; the id, peer and CreatedBy stay as stored.</summary>
    public async Task UpdateAsync(TimelineNote note, CancellationToken ct)
    {
        Validate(note);
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var row = await context.TimelineNotes.FirstOrDefaultAsync(n => n.Id == note.Id, ct).ConfigureAwait(false)
            ?? throw new KeyNotFoundException($"No timeline note {note.Id}.");
        row.AtUtcTicks = note.AtUtc.UtcTicks;
        row.EndUtcTicks = note.EndUtc?.UtcTicks;
        row.Text = note.Text;
        await context.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    public async Task DeleteAsync(long noteId, CancellationToken ct)
    {
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var deleted = await context.TimelineNotes.Where(n => n.Id == noteId).ExecuteDeleteAsync(ct).ConfigureAwait(false);
        if (deleted == 0)
        {
            throw new KeyNotFoundException($"No timeline note {noteId}.");
        }
    }

    public async Task<IReadOnlyList<TimelineNote>> ListAsync(
        DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct)
    {
        var from = fromUtc.UtcTicks;
        var to = toUtc.UtcTicks;
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var rows = await context.TimelineNotes.AsNoTracking()
            .Where(n => n.PeerId == peerId.Value && n.AtUtcTicks >= from && n.AtUtcTicks < to)
            .OrderBy(n => n.AtUtcTicks)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        return [.. rows.Select(row => new TimelineNote(
            row.Id,
            new DeviceId(row.PeerId),
            StoredTime.FromTicks(row.AtUtcTicks),
            StoredTime.FromTicks(row.EndUtcTicks),
            row.Text,
            row.CreatedBy))];
    }

    private static void Validate(TimelineNote note)
    {
        ArgumentNullException.ThrowIfNull(note);
        if (string.IsNullOrWhiteSpace(note.Text) || note.Text.Length > TimelineNote.MaxTextLength)
        {
            throw new ArgumentException($"A note is 1 to {TimelineNote.MaxTextLength} characters.", nameof(note));
        }

        if (note.EndUtc is { } end && end < note.AtUtc)
        {
            throw new ArgumentException("A note cannot end before it starts.", nameof(note));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(note.CreatedBy, nameof(note));
    }
}
