using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Messages;

namespace NetworkTester.Engine.SelfTest;

/// <summary>
/// The responder half of one self-test part (PRP 13): the real responder serves the session the self-test armed in this
/// device's own <see cref="SessionTable"/>; its Progress frames go straight to the initiator half, no control connection.
/// </summary>
internal sealed class LoopbackResponderSession(ArmedSession armed, IMonotonicClock clock, LoopbackTestSession initiator) : IResponderSession
{
    public RunId RunId => armed.RunId;

    public ArmedSession Armed => armed;

    public IMonotonicClock Clock => clock;

    public ValueTask SendProgressAsync(ProgressBody progress, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(progress);
        ct.ThrowIfCancellationRequested();
        initiator.ProgressWriter.TryWrite(progress);
        return ValueTask.CompletedTask;
    }

    /// <summary>A self-test is never a monitoring segment: an early Result has nowhere to go and is refused.</summary>
    public ValueTask SendResultAsync(ResultBody result, CancellationToken ct) =>
        throw new NotSupportedException("A self-test part sends its Result when it ends.");
}
