using Microsoft.Extensions.Logging;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runs;

namespace NetworkTester.Engine.Runners.TcpConnect;

/// <summary>
/// The responder half of the connect-time test (FEATURES 2.3.2), keyed <see cref="TestKind.TcpConnect"/>. It measures
/// nothing (the initiator times its own handshakes): it waits until the initiator has reset every granted attempt, or
/// at most attempts × interval + time-out + 1 s, Stop or the dead-man, and reports how many attempts it saw.
/// </summary>
public sealed partial class TcpConnectResponder : ITestResponder
{
    private static readonly TimeSpan s_extra = TimeSpan.FromSeconds(1);

    private readonly TcpDataPort _dataPort;
    private readonly ILogger<TcpConnectResponder> _logger;

    public TcpConnectResponder(TcpDataPort dataPort, ILogger<TcpConnectResponder> logger)
    {
        ArgumentNullException.ThrowIfNull(dataPort);
        ArgumentNullException.ThrowIfNull(logger);
        _dataPort = dataPort;
        _logger = logger;
    }

    public TestKind Kind => TestKind.TcpConnect;

    public async Task<ResponderReport> ServeAsync(TestSpec granted, IResponderSession session, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (granted is not TcpConnectSpec spec)
        {
            throw new ArgumentException("A connect responder serves TcpConnect specs only.", nameof(granted));
        }

        var tally = _dataPort.TallyFor(session.Armed);
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter((spec.Interval * spec.Attempts) + spec.Timeout + s_extra);
            await tally.WhenClosedAsync(spec.Attempts).WaitAsync(limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            LogEndedEarly(_logger, session.RunId, tally.Closed, spec.Attempts);
        }
        finally
        {
            _dataPort.Unregister(session.Armed.Token);
        }

        return ResponderReport.Empty(TestKind.TcpConnect) with { Received = tally.Accepted };
    }

    [LoggerMessage(EventId = 9141, Level = LogLevel.Debug, Message = "Run {RunId}: the connect session ended with {Closed} of {Attempts} attempts closed")]
    private static partial void LogEndedEarly(ILogger logger, RunId runId, int closed, int attempts);
}
