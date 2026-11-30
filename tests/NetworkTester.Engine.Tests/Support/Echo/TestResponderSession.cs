using System.Collections.Concurrent;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Messages;

namespace NetworkTester.Engine.Tests.Support.Echo;

/// <summary>A responder-side <see cref="IResponderSession"/> that records the Progress (and early Result) frames instead of sending them.</summary>
internal sealed class TestResponderSession(ArmedSession armed, IMonotonicClock clock) : IResponderSession
{
    public RunId RunId => armed.RunId;

    public ArmedSession Armed => armed;

    public IMonotonicClock Clock => clock;

    public ConcurrentQueue<ProgressBody> Progress { get; } = new();

    public ConcurrentQueue<ResultBody> Results { get; } = new();

    public ValueTask SendProgressAsync(ProgressBody progress, CancellationToken ct)
    {
        Progress.Enqueue(progress);
        return ValueTask.CompletedTask;
    }

    public ValueTask SendResultAsync(ResultBody result, CancellationToken ct)
    {
        Results.Enqueue(result);
        return ValueTask.CompletedTask;
    }
}
