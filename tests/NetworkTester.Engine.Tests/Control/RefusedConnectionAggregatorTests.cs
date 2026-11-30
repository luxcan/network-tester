using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.Domain.Activity;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Persistence;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Control;

public sealed class RefusedConnectionAggregatorTests
{
    [Fact]
    public async Task RefusedConnectionAggregator_StoreThrowsAnyException_LoggedAndDisposeStillCompletes()
    {
        var store = new ThrowingActivityLog();
        var aggregator = new RefusedConnectionAggregator(store, TestTimes.NewFakeTime(), NullLogger<RefusedConnectionAggregator>.Instance);
        aggregator.Count(IPAddress.Parse("10.20.0.5"));

        var dispose = async () => await aggregator.DisposeAsync();

        await dispose.Should().NotThrowAsync("an aggregated row is best effort; a store fault (EF Core / SQLite in Storage) is logged");
        store.Attempts.Should().Be(1);
    }

    /// <summary>Stands in for a store type Engine cannot name (DbUpdateException, SqliteException).</summary>
    private sealed class ThrowingActivityLog : IActivityLog
    {
        public int Attempts { get; private set; }

        public Task AppendAsync(ActivityEntry entry, CancellationToken ct)
        {
            Attempts++;
            return Task.FromException(new NotSupportedException("The database is locked."));
        }

        public Task<IReadOnlyList<ActivityEntry>> QueryAsync(ActivityQuery query, CancellationToken ct) => Task.FromResult<IReadOnlyList<ActivityEntry>>([]);
    }
}
