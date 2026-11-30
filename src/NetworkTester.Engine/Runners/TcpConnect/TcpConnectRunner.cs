using System.Net;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Timing;

namespace NetworkTester.Engine.Runners.TcpConnect;

/// <summary>
/// The initiator half of the connect-time test (FEATURES 2.3.2, M-12), keyed <see cref="TestKind.TcpConnect"/>: the
/// granted number of handshakes to the peer's data port, <c>Interval</c> apart from attempt start, each timed on the
/// monotonic clock and reset at once (linger 0, no hello sent: P-12.4). Time-out = InitialRto × 3 + 1 s (Windows'
/// "Internet" setting), or the granted time-out when that is shorter; an attempt lasting at least InitialRto is
/// "SYN retransmitted". Runs on its own thread ("nt-connect") and waits between attempts on the token, never a timer.
/// </summary>
public sealed partial class TcpConnectRunner : ITestRunner
{
    public const string ThreadName = "nt-connect";

    private readonly ITcpSettingsInfo _tcpSettings;
    private readonly TimeProvider _time;
    private readonly ILogger<TcpConnectRunner> _logger;
    private readonly ITcpConnector _connector;

    public TcpConnectRunner(ITcpSettingsInfo tcpSettings, TimeProvider time, ILogger<TcpConnectRunner> logger)
        : this(tcpSettings, time, logger, new SocketTcpConnector())
    {
    }

    internal TcpConnectRunner(ITcpSettingsInfo tcpSettings, TimeProvider time, ILogger<TcpConnectRunner> logger, ITcpConnector connector)
    {
        ArgumentNullException.ThrowIfNull(tcpSettings);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(connector);
        _tcpSettings = tcpSettings;
        _time = time;
        _logger = logger;
        _connector = connector;
    }

    public TestKind Kind => TestKind.TcpConnect;

    /// <summary>M-12: InitialRto × 3 + 1 s, unless the granted spec allows less.</summary>
    public static TimeSpan TimeoutFor(TcpConnectSpec spec, TimeSpan initialRto)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var rule = (initialRto * NetworkTesterDefaults.ConnectTimeoutRtoMultiplier) + NetworkTesterDefaults.ConnectTimeoutExtra;
        return spec.Timeout > TimeSpan.Zero && spec.Timeout < rule ? spec.Timeout : rule;
    }

    public async Task<TestRunnerOutput> RunAsync(TestSpec granted, ITestSession session, IProgress<RunSample> progress, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(progress);
        if (granted is not TcpConnectSpec spec)
        {
            throw new ArgumentException("The connect runner runs TcpConnect specs only.", nameof(granted));
        }

        if (spec.Attempts <= 0 || spec.Interval < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(granted), "The granted connect spec has no attempts to make.");
        }

        var initialRto = _tcpSettings.InitialRto;
        var timeout = TimeoutFor(spec, initialRto);
        var peer = new IPEndPoint(session.PeerAddress, session.PeerDataPort);
        var attempts = new List<ConnectAttempt>(spec.Attempts);
        var startUtc = _time.GetUtcNow();
        await DedicatedThread.Run(ThreadName, () => Attempt(spec, peer, timeout, initialRto, session.Clock, attempts, progress, ct)).ConfigureAwait(false);
        var output = new TcpConnectRunnerOutput([.. attempts], initialRto, timeout, startUtc, _time.GetUtcNow());
        var connected = attempts.Count(a => a.Outcome == ConnectOutcome.Connected);
        LogFinished(_logger, session.RunId, attempts.Count, connected, (long)timeout.TotalMilliseconds);
        return output;
    }

    private void Attempt(
        TcpConnectSpec spec,
        IPEndPoint peer,
        TimeSpan timeout,
        TimeSpan initialRto,
        IMonotonicClock clock,
        List<ConnectAttempt> attempts,
        IProgress<RunSample> progress,
        CancellationToken ct)
    {
        var intervalNs = spec.Interval.Ticks * TimeSpan.NanosecondsPerTick;
        for (var i = 0; i < spec.Attempts && !ct.IsCancellationRequested; i++)
        {
            var startNs = clock.NowNs();
            var result = _connector.Connect(peer, timeout, clock);
            var connected = result.Outcome == ConnectOutcome.Connected;
            var duration = Math.Max(0, result.DurationNs);
            var attempt = new ConnectAttempt(
                i,
                connected ? duration : null,
                result.Outcome,
                connected && ConnectTimeAnalyzer.IsSynRetransmitted(duration, initialRto));
            attempts.Add(attempt);
            progress.Report(new RunSample.ConnectDone(attempt));

            var waitMs = (startNs + intervalNs - clock.NowNs()) / 1_000_000;
            if (i < spec.Attempts - 1 && waitMs > 0)
            {
                // Spacing only, not a measured interval: a wait on the token, so Stop ends it at once.
                ct.WaitHandle.WaitOne(TimeSpan.FromMilliseconds(waitMs));
            }
        }
    }

    [LoggerMessage(EventId = 9140, Level = LogLevel.Information, Message = "Run {RunId}: {Attempts} connect attempts, {Connected} connected, time-out {TimeoutMs} ms")]
    private static partial void LogFinished(ILogger logger, RunId runId, int attempts, int connected, long timeoutMs);
}
