using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.HostMetrics;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Runners.TcpConnect;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Runners.TcpThroughput;

/// <summary>
/// The initiator half of one throughput direction (FEATURES 2.3.3, M-13), keyed <see cref="TestKind.TcpThroughput"/>.
/// It opens the granted streams to the responder's data port (the window override, when set, before connect: G1),
/// writes the 32-byte hello on each (purpose 2 forward, 3 reverse: P-12.4) and starts the direction's clock once every
/// stream is connected or has failed (G14). Forward: one pacing thread sends at the grant; the receiver goodput comes
/// from the responder's <c>Progress.throughput</c> (G9). Reverse: this side receives and counts per second; the sender
/// statistics come back in the responder's Result. Either way it never listens (G8). The loaded span starts after the
/// warm-up and ends with the direction (G12); Stop resets every socket at once (G7).
/// </summary>
public sealed partial class TcpThroughputRunner : ITestRunner
{
    internal static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(3);

    /// <summary>How long the responder's last seconds may take to arrive after a forward direction ends normally.</summary>
    internal static readonly TimeSpan FinalProgressWait = TimeSpan.FromMilliseconds(1_500);

    private const string UnknownAutoTuning = "unknown";
    private const int MaxSecondsBeyondGrant = 10;

    private readonly ITcpInfoReader _tcpInfo;
    private readonly ITcpSettingsInfo _tcpSettings;
    private readonly IPreciseWaiterFactory _waiters;
    private readonly MeasurementModeScope.Factory _measurementMode;
    private readonly TestTrafficMeter _traffic;
    private readonly PacingCpuMeter _pacing;
    private readonly ILogger<TcpThroughputRunner> _logger;
    private readonly IStreamSocketSetup _setup;
    private readonly TimeProvider _time;

    public TcpThroughputRunner(
        ITcpInfoReader tcpInfo,
        ITcpSettingsInfo tcpSettings,
        IPreciseWaiterFactory waiters,
        MeasurementModeScope.Factory measurementMode,
        TestTrafficMeter traffic,
        PacingCpuMeter pacing,
        TimeProvider time,
        ILogger<TcpThroughputRunner> logger)
        : this(tcpInfo, tcpSettings, waiters, measurementMode, traffic, pacing, time, logger, new SocketStreamSetup())
    {
    }

    /// <summary>Tests replace the socket setup to spy on the window override and its order.</summary>
    internal TcpThroughputRunner(
        ITcpInfoReader tcpInfo,
        ITcpSettingsInfo tcpSettings,
        IPreciseWaiterFactory waiters,
        MeasurementModeScope.Factory measurementMode,
        TestTrafficMeter traffic,
        PacingCpuMeter pacing,
        TimeProvider time,
        ILogger<TcpThroughputRunner> logger,
        IStreamSocketSetup setup)
    {
        ArgumentNullException.ThrowIfNull(tcpInfo);
        ArgumentNullException.ThrowIfNull(tcpSettings);
        ArgumentNullException.ThrowIfNull(waiters);
        ArgumentNullException.ThrowIfNull(measurementMode);
        ArgumentNullException.ThrowIfNull(traffic);
        ArgumentNullException.ThrowIfNull(pacing);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(time);
        _tcpInfo = tcpInfo;
        _tcpSettings = tcpSettings;
        _waiters = waiters;
        _measurementMode = measurementMode;
        _traffic = traffic;
        _pacing = pacing;
        _logger = logger;
        _setup = setup;
        _time = time;
    }

    public TestKind Kind => TestKind.TcpThroughput;

    public async Task<TestRunnerOutput> RunAsync(TestSpec granted, ITestSession session, IProgress<RunSample> progress, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(progress);
        if (granted is not TcpThroughputSpec spec)
        {
            throw new ArgumentException("The throughput runner runs TcpThroughput specs only.", nameof(granted));
        }

        if (spec.RateMbps <= 0 || spec.Streams is <= 0 or > NetworkTesterDefaults.ThroughputMaxStreamsExpert || spec.WriteBytes <= 0
            || spec.Omit < TimeSpan.Zero || spec.Omit.Ticks % TimeSpan.TicksPerSecond != 0 || spec.DurationPerDirection <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(granted), "The granted throughput spec has nothing to move.");
        }

        using var mode = _measurementMode.Enter();
        var startUtc = _time.GetUtcNow();
        var streams = await ConnectAsync(spec, session, ct).ConfigureAwait(false);
        if (streams.Count == 0)
        {
            throw new IOException($"No throughput stream could connect to {session.PeerName}.");
        }

        if (streams.Count < spec.Streams)
        {
            LogMissingStreams(_logger, session.RunId, streams.Count, spec.Streams);
        }

        try
        {
            var output = spec.Direction == TestDirection.InitiatorToResponder
                ? await SendAsync(spec, session, streams, progress, startUtc, ct).ConfigureAwait(false)
                : await ReceiveAsync(spec, session, streams, progress, startUtc, ct).ConfigureAwait(false);
            LogFinished(_logger, session.RunId, spec.Direction, output.BytesAfterOmit, output.Intervals.Count, streams.Count, output.LocalStatsUnavailable);
            return output;
        }
        finally
        {
            foreach (var stream in streams)
            {
                stream.Abort();
            }
        }
    }

    private static long Nanoseconds(TimeSpan span) => span.Ticks * TimeSpan.NanosecondsPerTick;

    private static int OmitSeconds(TcpThroughputSpec spec) => (int)Math.Ceiling(spec.Omit.TotalSeconds);

    /// <summary>Every granted stream, in parallel; one that cannot connect or send its hello is reported, not fatal (§8 Q3).</summary>
    private async Task<List<ThroughputStream>> ConnectAsync(TcpThroughputSpec spec, ITestSession session, CancellationToken ct)
    {
        var purpose = spec.Direction == TestDirection.InitiatorToResponder ? StreamHello.PurposeThroughputForward : StreamHello.PurposeThroughputReverse;
        var hellos = new byte[spec.Streams][];
        using (var mac = new ProbeMac(session.MacKey.Span))
        {
            for (var i = 0; i < hellos.Length; i++)
            {
                hellos[i] = new byte[StreamHello.Length];
                StreamHello.Write(hellos[i], session.Token, (uint)i, purpose, mac);
            }
        }

        var peer = new IPEndPoint(session.PeerAddress, session.PeerDataPort);
        var connected = await Task.WhenAll(Enumerable.Range(0, spec.Streams).Select(i => ConnectOneAsync(spec, peer, i, hellos[i], session.RunId, ct))).ConfigureAwait(false);
        List<ThroughputStream> streams = [.. connected.OfType<ThroughputStream>()];
        if (ct.IsCancellationRequested)
        {
            // Stop while connecting: the streams that came are reset too (G7), not left to the GC.
            foreach (var stream in streams)
            {
                stream.Abort();
            }

            ct.ThrowIfCancellationRequested();
        }

        return streams;
    }

    private async Task<ThroughputStream?> ConnectOneAsync(TcpThroughputSpec spec, IPEndPoint peer, int index, byte[] hello, RunId runId, CancellationToken ct)
    {
        var socket = new Socket(peer.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            if (spec.WindowOverrideBytes is { } window)
            {
                _setup.SetBufferSizes(socket, window);
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(ConnectTimeout);
            await _setup.ConnectAsync(socket, peer, timeout.Token).ConfigureAwait(false);
            await socket.SendAsync(hello, SocketFlags.None, timeout.Token).ConfigureAwait(false);
            return new ThroughputStream(socket, index);
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException)
        {
            LogStreamFailed(_logger, runId, index, ex is SocketException socketError ? socketError.SocketErrorCode.ToString() : "timed out");
            new ThroughputStream(socket, index).Abort();
            return null;
        }
    }

    /// <summary>Forward: pace on this side, read the responder's seconds as they come.</summary>
    private async Task<TcpThroughputRunnerOutput> SendAsync(
        TcpThroughputSpec spec, ITestSession session, List<ThroughputStream> streams, IProgress<RunSample> progress, DateTimeOffset startUtc, CancellationToken ct)
    {
        var clock = session.Clock;
        var sender = new ThroughputSender(streams, clock, _waiters, _tcpInfo, _traffic, _pacing, _tcpSettings.CongestionProvider ?? string.Empty, spec.RateMbps, spec.WriteBytes);
        var intervals = new List<ThroughputInterval>();
        using var collecting = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var peerSeconds = CollectPeerSecondsAsync(spec, session, intervals, progress, collecting.Token);
        var startNs = clock.NowNs();
        var omitBoundaryNs = startNs + Nanoseconds(spec.Omit);
        var endNs = omitBoundaryNs + Nanoseconds(spec.DurationPerDirection);
        try
        {
            await DedicatedThread.Run(
                ThroughputSender.ThreadName,
                () => sender.Run(startNs, omitBoundaryNs, endNs, () => session.Load.MarkLoaded(spec.Direction, omitBoundaryNs), ct)).ConfigureAwait(false);
        }
        catch
        {
            // The pacing thread failed: the collector must not outlive this direction on a disposed token source.
            await collecting.CancelAsync().ConfigureAwait(false);
            await peerSeconds.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            throw;
        }
        finally
        {
            session.Load.MarkIdle(clock.NowNs());
            foreach (var stream in streams)
            {
                stream.Abort();
            }
        }

        // The responder closes its last (partial) second when the resets reach it; after Stop there is no time to wait.
        if (ct.IsCancellationRequested)
        {
            await collecting.CancelAsync().ConfigureAwait(false);
        }
        else
        {
            collecting.CancelAfter(FinalProgressWait);
        }

        await peerSeconds.ConfigureAwait(false);
        List<ThroughputInterval> received;
        lock (intervals)
        {
            received = [.. intervals.OrderBy(i => i.Second)];
        }

        var afterOmit = received.Where(i => !i.IsOmit).ToList();
        var spanNs = Math.Min(afterOmit.Count * 1_000_000_000L, Nanoseconds(spec.DurationPerDirection));
        var stats = streams.Select(s => s.LastStats).OfType<StreamTcpStats>().ToList();
        return new TcpThroughputRunnerOutput(
            spec,
            received,
            afterOmit.Sum(i => i.ReceivedBytes),
            spanNs,
            stats,
            sender.StatsUnavailable || stats.Count == 0,
            UnknownAutoTuning,
            startUtc,
            _time.GetUtcNow());
    }

    /// <summary>
    /// The responder's <c>Progress.throughput</c> of this direction (G9), mapped to <see cref="ThroughputInterval"/>. Every
    /// test of a concurrent phase sees every frame, so frames without throughput, of the other direction, a repeated
    /// second or an impossible shape (a frame from the wire is hostile) are skipped.
    /// </summary>
    private static async Task CollectPeerSecondsAsync(
        TcpThroughputSpec spec, ITestSession session, List<ThroughputInterval> intervals, IProgress<RunSample> progress, CancellationToken ct)
    {
        var omitSeconds = OmitSeconds(spec);
        var lastSecond = omitSeconds + (int)Math.Ceiling(spec.DurationPerDirection.TotalSeconds) + MaxSecondsBeyondGrant;
        var seen = new HashSet<int>();
        try
        {
            while (await session.NextPeerProgressAsync(ct).ConfigureAwait(false) is { } body)
            {
                if (body.Throughput is not { } throughput
                    || throughput.Direction != spec.Direction
                    || body.Second < 0 || body.Second > lastSecond
                    || throughput.ReceivedBytes < 0
                    || throughput.StreamBytes.Count > spec.Streams
                    || throughput.StreamBytes.Any(b => b < 0)
                    || !seen.Add(body.Second))
                {
                    continue;
                }

                var interval = ToInterval(spec, body.Second, throughput, omitSeconds);
                lock (intervals)
                {
                    intervals.Add(interval);
                }

                progress.Report(new RunSample.ThroughputSecond(interval));
            }
        }
        catch (OperationCanceledException)
        {
            // The direction is over (or stopped): the seconds that came are the result.
        }
    }

    private static ThroughputInterval ToInterval(TcpThroughputSpec spec, int second, ProgressThroughputDto throughput, int omitSeconds)
    {
        var perStream = new long[spec.Streams];
        for (var i = 0; i < throughput.StreamBytes.Count; i++)
        {
            perStream[i] = throughput.StreamBytes[i];
        }

        return new ThroughputInterval(spec.Direction, second, throughput.ReceivedBytes, second < omitSeconds, perStream);
    }

    /// <summary>Reverse: receive and count on this side; the responder's sender statistics arrive with its Result.</summary>
    private async Task<TcpThroughputRunnerOutput> ReceiveAsync(
        TcpThroughputSpec spec, ITestSession session, List<ThroughputStream> streams, IProgress<RunSample> progress, DateTimeOffset startUtc, CancellationToken ct)
    {
        var clock = session.Clock;
        var intervals = new List<ThroughputInterval>();
        var receiver = new ThroughputReceiver(
            streams,
            clock,
            _waiters,
            _traffic,
            spec.Direction,
            OmitSeconds(spec),
            spec.Streams,
            pacedRateMbps: null,
            interval =>
            {
                intervals.Add(interval);
                progress.Report(new RunSample.ThroughputSecond(interval));
            });
        var startNs = clock.NowNs();
        var omitBoundaryNs = startNs + Nanoseconds(spec.Omit);
        var lengthNs = Nanoseconds(spec.Omit + spec.DurationPerDirection);
        try
        {
            await DedicatedThread.Run(
                ThroughputReceiver.ThreadName,
                () => receiver.Run(startNs, lengthNs, startNs + lengthNs, () => session.Load.MarkLoaded(spec.Direction, omitBoundaryNs), ct)).ConfigureAwait(false);
        }
        finally
        {
            session.Load.MarkIdle(clock.NowNs());
            foreach (var stream in streams)
            {
                stream.Abort();
            }
        }

        // M-13: from the omit boundary to the last byte or the end of the granted duration, whichever is earlier.
        var lastNs = Math.Min(receiver.LastByteNs, startNs + lengthNs);
        var spanNs = Math.Max(0, lastNs - omitBoundaryNs);
        return new TcpThroughputRunnerOutput(
            spec,
            intervals,
            receiver.BytesAfterOmit,
            spanNs,
            [],
            LocalStatsUnavailable: false,
            _tcpSettings.AutoTuningLevel,
            startUtc,
            _time.GetUtcNow());
    }

    [LoggerMessage(EventId = 9160, Level = LogLevel.Information, Message = "Run {RunId}: throughput {Direction} received {Bytes} bytes after the warm-up in {Seconds} s on {Streams} stream(s); TCP stats unavailable {Unavailable}")]
    private static partial void LogFinished(ILogger logger, RunId runId, TestDirection direction, long bytes, int seconds, int streams, bool unavailable);

    [LoggerMessage(EventId = 9161, Level = LogLevel.Warning, Message = "Run {RunId}: {Connected} of {Granted} throughput streams connected")]
    private static partial void LogMissingStreams(ILogger logger, RunId runId, int connected, int granted);

    [LoggerMessage(EventId = 9162, Level = LogLevel.Information, Message = "Run {RunId}: throughput stream {Index} did not connect ({Error})")]
    private static partial void LogStreamFailed(ILogger logger, RunId runId, int index, string error);
}
