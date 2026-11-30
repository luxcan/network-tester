using System.Collections.Concurrent;
using NetworkTester.Domain.Clock;
using NetworkTester.Engine.Clock;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>
/// A scripted <see cref="ISntpQuery"/>: answers with <see cref="Next"/> (a function of the server and the time of the
/// query), records every server asked, and can throw. The default answer is "could not reach" so no test ever sends
/// a real SNTP query.
/// </summary>
internal sealed class FakeSntpQuery(TimeProvider time) : ISntpQuery
{
    public ConcurrentQueue<string> Servers { get; } = new();

    public Func<string, DateTimeOffset, SntpQueryResult> Next { get; set; } =
        (server, _) => SntpQueryResult.Failed($"Could not reach {server} (UDP 123).");

    public Exception? Throw { get; set; }

    public int Count => Servers.Count;

    public Task<SntpQueryResult> QueryAsync(string server, CancellationToken ct)
    {
        Servers.Enqueue(server);
        if (Throw is { } failure)
        {
            throw failure;
        }

        return Task.FromResult(Next(server, time.GetUtcNow()));
    }

    /// <summary>A good answer: the given offset and bound, measured now.</summary>
    public static Func<string, DateTimeOffset, SntpQueryResult> Good(double offsetMs, double boundMs) =>
        (server, now) => new SntpQueryResult(new SntpMeasurement(server, offsetMs, boundMs, now), null);
}
