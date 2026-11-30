using NetworkTester.Domain.Activity;

namespace NetworkTester.Engine.Persistence;

public interface IActivityLog
{
    Task AppendAsync(ActivityEntry entry, CancellationToken ct);

    /// <summary>Entries in [from, to) matching the filter, newest first, at most <see cref="ActivityQuery.Limit"/>.</summary>
    Task<IReadOnlyList<ActivityEntry>> QueryAsync(ActivityQuery query, CancellationToken ct);
}
