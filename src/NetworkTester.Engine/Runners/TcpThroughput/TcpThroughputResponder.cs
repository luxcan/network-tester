using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.HostMetrics;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Runners.TcpConnect;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Messages;

namespace NetworkTester.Engine.Runners.TcpThroughput;

/// <summary>
/// The responder half of one throughput direction (FEATURES 2.3.3, protocol.md P-12.4), keyed
/// <see cref="TestKind.TcpThroughput"/>. Every connection is opened by the initiator (G8): this side takes the granted
/// streams from <see cref="TcpDataPort"/> (purpose 2 forward, 3 reverse; index below the grant), waiting at most 2 s
/// after the first for the rest (G14). Forward: it READS at the granted rate only (G6) and sends one
/// <c>Progress.throughput</c> a second (receiver goodput, G9). Reverse: it SENDS on those same connections with its own
/// bucket at the granted rate and returns the sender statistics in <c>Result.tcpStreams</c>. It never trusts the
/// initiator's rate: the bucket is the armed grant's. Ends at warm-up + duration + 1 s after the streams came, when the
/// initiator resets them, on Stop or on the dead-man; the sockets always close with RST (G7).
/// </summary>
public sealed partial class TcpThroughputResponder : ITestResponder
{
    internal static readonly TimeSpan FirstStreamWait = TimeSpan.FromSeconds(4);
    internal static readonly TimeSpan OtherStreamsWait = TimeSpan.FromSeconds(2);
    internal static readonly TimeSpan EndGrace = TimeSpan.FromSeconds(1);

    private readonly TcpDataPort _dataPort;
    private readonly ITcpInfoReader _tcpInfo;
    private readonly ITcpSettingsInfo _tcpSettings;
    private readonly IPreciseWaiterFactory _waiters;
    private readonly TestTrafficMeter _traffic;
    private readonly PacingCpuMeter _pacing;
    private readonly ILogger<TcpThroughputResponder> _logger;
    private long _refusedStreams;

    public TcpThroughputResponder(
        TcpDataPort dataPort,
        ITcpInfoReader tcpInfo,
        ITcpSettingsInfo tcpSettings,
        IPreciseWaiterFactory waiters,
        TestTrafficMeter traffic,
        PacingCpuMeter pacing,
        ILogger<TcpThroughputResponder> logger)
    {
        ArgumentNullException.ThrowIfNull(dataPort);
        ArgumentNullException.ThrowIfNull(tcpInfo);
        ArgumentNullException.ThrowIfNull(tcpSettings);
        ArgumentNullException.ThrowIfNull(waiters);
        ArgumentNullException.ThrowIfNull(traffic);
        ArgumentNullException.ThrowIfNull(pacing);
        ArgumentNullException.ThrowIfNull(logger);
        _dataPort = dataPort;
        _tcpInfo = tcpInfo;
        _tcpSettings = tcpSettings;
        _waiters = waiters;
        _traffic = traffic;
        _pacing = pacing;
        _logger = logger;
    }

    public TestKind Kind => TestKind.TcpThroughput;

    /// <summary>Streams reset since start for a wrong purpose, an index at or above the grant, a duplicate or lateness (tests, diagnostics).</summary>
    internal long RefusedStreams => Interlocked.Read(ref _refusedStreams);

    public async Task<ResponderReport> ServeAsync(TestSpec granted, IResponderSession session, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (granted is not TcpThroughputSpec spec)
        {
            throw new ArgumentException("A throughput responder serves TcpThroughput specs only.", nameof(granted));
        }

        if (spec.RateMbps <= 0 || spec.Streams <= 0 || spec.WriteBytes <= 0 || spec.Omit < TimeSpan.Zero || spec.Omit.Ticks % TimeSpan.TicksPerSecond != 0
            || spec.DurationPerDirection <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(granted), "The granted throughput spec has nothing to move.");
        }

        var forward = spec.Direction == TestDirection.InitiatorToResponder;
        var collector = new ThroughputStreamCollector(
            spec.Streams,
            forward ? StreamHello.PurposeThroughputForward : StreamHello.PurposeThroughputReverse,
            spec.WindowOverrideBytes);
        var token = session.Armed.Token;
        _dataPort.RegisterStreamTarget(token, collector);
        IReadOnlyList<ThroughputStream> streams = [];
        try
        {
            await WaitForStreamsAsync(collector, ct).ConfigureAwait(false);
            streams = collector.Close();
            if (streams.Count < spec.Streams)
            {
                LogMissingStreams(_logger, session.RunId, streams.Count, spec.Streams);
            }

            if (streams.Count == 0 || ct.IsCancellationRequested)
            {
                return Report(0, []);
            }

            return forward
                ? await ReceiveAsync(spec, session, streams, ct).ConfigureAwait(false)
                : await SendAsync(spec, session, streams, ct).ConfigureAwait(false);
        }
        finally
        {
            _dataPort.Unregister(token);
            foreach (var stream in collector.Close())
            {
                stream.Abort();
            }

            Interlocked.Add(ref _refusedStreams, collector.Refused);
            if (collector.Refused > 0)
            {
                LogRefusedStreams(_logger, session.RunId, collector.Refused);
            }
        }
    }

    private static ResponderReport Report(long received, IReadOnlyList<StreamTcpStats> streams) =>
        ResponderReport.Empty(TestKind.TcpThroughput) with { Received = received, TcpStreams = streams };

    private static long Nanoseconds(TimeSpan span) => span.Ticks * TimeSpan.NanosecondsPerTick;

    /// <summary>G14: the first stream within 4 s of Start, the rest within 2 s of it; a stop ends the wait.</summary>
    private static async Task WaitForStreamsAsync(ThroughputStreamCollector collector, CancellationToken ct)
    {
        try
        {
            await collector.First.WaitAsync(FirstStreamWait, ct).ConfigureAwait(false);
            await collector.All.WaitAsync(OtherStreamsWait, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
        {
            // Run on the streams that came (§8 Q3); none at all ends the session with an empty report.
        }
    }

    /// <summary>Forward: paced reads, one Progress a second; the report carries the bytes after the warm-up.</summary>
    private async Task<ResponderReport> ReceiveAsync(TcpThroughputSpec spec, IResponderSession session, IReadOnlyList<ThroughputStream> streams, CancellationToken ct)
    {
        var seconds = Channel.CreateUnbounded<ThroughputInterval>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
        var clock = session.Clock;
        var receiver = new ThroughputReceiver(
            streams, clock, _waiters, _traffic, spec.Direction, OmitSeconds(spec), spec.Streams, spec.RateMbps, interval => seconds.Writer.TryWrite(interval));
        var lengthNs = Nanoseconds(spec.Omit + spec.DurationPerDirection);
        var noDataDeadline = clock.NowNs() + Nanoseconds(OtherStreamsWait + EndGrace);
        var receiving = DedicatedThread.Run(ThroughputReceiver.ThreadName, () => receiver.Run(null, lengthNs, noDataDeadline, null, ct));
        _ = receiving.ContinueWith(_ => seconds.Writer.TryComplete(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        try
        {
            await foreach (var interval in seconds.Reader.ReadAllAsync(ct).ConfigureAwait(false))
            {
                var body = new ProgressBody(interval.Second, Throughput: new ProgressThroughputDto(interval.Direction, interval.ReceivedBytes, interval.StreamBytes));
                await session.SendProgressAsync(body, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            LogStopped(_logger, session.RunId);
        }

        await receiving.ConfigureAwait(false);
        LogReceived(_logger, session.RunId, receiver.TotalBytes, streams.Count);
        return Report(receiver.BytesAfterOmit, []);
    }

    /// <summary>Reverse: this side sends at the grant with its own bucket; the sender statistics go back in the Result.</summary>
    private async Task<ResponderReport> SendAsync(TcpThroughputSpec spec, IResponderSession session, IReadOnlyList<ThroughputStream> streams, CancellationToken ct)
    {
        var clock = session.Clock;
        var sender = new ThroughputSender(
            streams, clock, _waiters, _tcpInfo, _traffic, _pacing, _tcpSettings.CongestionProvider ?? string.Empty, spec.RateMbps, spec.WriteBytes);
        var startNs = clock.NowNs();
        var endNs = startNs + Nanoseconds(spec.Omit + spec.DurationPerDirection + EndGrace);
        await DedicatedThread.Run(ThroughputSender.ThreadName, () => sender.Run(startNs, startNs, endNs, null, ct)).ConfigureAwait(false);
        var stats = streams.Select(s => s.LastStats).OfType<StreamTcpStats>().ToList();
        LogSent(_logger, session.RunId, sender.BytesSent, streams.Count, sender.StatsUnavailable, sender.IdealSendBacklog ?? -1);
        return Report(sender.BytesSent, stats);
    }

    private static int OmitSeconds(TcpThroughputSpec spec) => (int)Math.Ceiling(spec.Omit.TotalSeconds);

    [LoggerMessage(EventId = 9150, Level = LogLevel.Information, Message = "Run {RunId}: throughput received {Bytes} bytes on {Streams} stream(s)")]
    private static partial void LogReceived(ILogger logger, RunId runId, long bytes, int streams);

    [LoggerMessage(EventId = 9151, Level = LogLevel.Information, Message = "Run {RunId}: throughput sent {Bytes} bytes on {Streams} stream(s); TCP stats unavailable {Unavailable}; ideal send backlog {Backlog}")]
    private static partial void LogSent(ILogger logger, RunId runId, long bytes, int streams, bool unavailable, int backlog);

    [LoggerMessage(EventId = 9152, Level = LogLevel.Warning, Message = "Run {RunId}: {Connected} of {Granted} throughput streams connected")]
    private static partial void LogMissingStreams(ILogger logger, RunId runId, int connected, int granted);

    [LoggerMessage(EventId = 9153, Level = LogLevel.Warning, Message = "Run {RunId}: {Count} throughput stream(s) refused (purpose, index above the grant, duplicate or late)")]
    private static partial void LogRefusedStreams(ILogger logger, RunId runId, int count);

    [LoggerMessage(EventId = 9154, Level = LogLevel.Debug, Message = "Run {RunId}: the throughput session was stopped")]
    private static partial void LogStopped(ILogger logger, RunId runId);
}
