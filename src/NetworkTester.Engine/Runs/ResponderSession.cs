using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Clock;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Messages;

namespace NetworkTester.Engine.Runs;

/// <summary>
/// The <see cref="IResponderSession"/> of one armed test: its Progress frames go out on the run's control connection,
/// every one with this device's clock anchor (wall and monotonic ns read together) for the peer clock cross-check
/// (M-19, PRP 12 G10) unless the responder set one itself.
/// </summary>
internal sealed class ResponderSession(ArmedSession armed, IMonotonicClock clock, TimeProvider time, ControlConnection connection) : IResponderSession
{
    public RunId RunId => armed.RunId;

    public ArmedSession Armed => armed;

    public IMonotonicClock Clock => clock;

    public ValueTask SendProgressAsync(ProgressBody progress, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(progress);
        var anchored = progress.ClockAnchor is null ? progress with { ClockAnchor = ClockAnchors.Now(clock, time) } : progress;
        return connection.SendAsync(MessageTypes.Progress, anchored, armed.RunId, ct);
    }

    public ValueTask SendResultAsync(ResultBody result, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(result);
        return connection.SendAsync(MessageTypes.Result, result, armed.RunId, ct);
    }
}
