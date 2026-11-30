using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Messages;

namespace NetworkTester.Engine.Runs;

/// <summary>What a responder gets for one armed session.</summary>
public interface IResponderSession
{
    RunId RunId { get; }

    /// <summary>Token, MAC, source address, granted spec, expiry.</summary>
    ArmedSession Armed { get; }

    IMonotonicClock Clock { get; }

    /// <summary>One <c>Progress</c> frame on the run's control connection (at most one per second per test).</summary>
    ValueTask SendProgressAsync(ProgressBody progress, CancellationToken ct);

    /// <summary>
    /// One <c>Result</c> frame before the test ends (PRP 14 G3: a monitoring segment's per-minute received set,
    /// <c>chunk: n, last: false</c>); the final Result is still sent by the host from the returned report.
    /// </summary>
    ValueTask SendResultAsync(ResultBody result, CancellationToken ct);
}
