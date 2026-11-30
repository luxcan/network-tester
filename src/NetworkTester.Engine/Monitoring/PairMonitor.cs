using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Runs;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Serialization;

namespace NetworkTester.Engine.Monitoring;

/// <summary>
/// The never-ending low-rate echo of ONE pair, on the designated initiator (M-22, PRP 14 G1-G5): consecutive segments
/// of a light <c>udpEcho</c> session negotiated on the peer link - the first on the next minute boundary plus a random
/// phase, each one ending on the next whole hour, segment n + 1 requested 15 s before segment n ends and started on its
/// boundary - through PRP 09's echo core. Finalised probes feed the minute rollups (<see cref="MinuteRollupBuilder"/>),
/// the outage detector and the hourly raw chunks of the pair's pseudo-run (only while the disk gate keeps raw samples);
/// the responder's per-minute Results split each minute's loss by direction. Store writes run in order on one writer
/// task, never on the runner's threads. A refused segment ends the monitor (<see cref="Refusal"/> says why).
/// </summary>
internal sealed partial class PairMonitor : IAsyncDisposable
{
    private const string Requester = "monitoring";
    private static readonly TimeSpan s_stopWithin = TimeSpan.FromSeconds(2);

    private readonly PairMonitorContext _context;
    private readonly Func<MinuteRollup, Task> _onMinute;
    private readonly Lock _lock = new();
    private readonly MinuteRollupBuilder _builder;
    private readonly OutageDetector _outage;
    private readonly HourlyChunkWriter<EchoSample> _raw;
    private readonly Channel<Func<Task>> _work = Channel.CreateUnbounded<Func<Task>>(new UnboundedChannelOptions { SingleReader = true });
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentDictionary<RunId, CancellationTokenSource> _active = new();
    private readonly List<Task> _segments = [];
    private readonly TimeSpan _phase;
    private Task? _loop;
    private Task? _writer;
    private int _stopped;

    public PairMonitor(PairMonitorContext context, DeviceId peer, string localName, string peerName, int ratePps, Func<MinuteRollup, Task> onMinute)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(localName);
        ArgumentException.ThrowIfNullOrWhiteSpace(peerName);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ratePps);
        ArgumentNullException.ThrowIfNull(onMinute);
        _context = context;
        _onMinute = onMinute;
        Peer = peer;
        LocalName = localName;
        PeerName = peerName;
        RatePps = ratePps;
        _phase = MonitoringSegmentPlanner.RandomPhase(ratePps, Random.Shared);
        _builder = new MinuteRollupBuilder(peer, NetworkTesterDefaults.EchoLateThreshold, NetworkTesterDefaults.MonitoringSettleSlack, NetworkTesterDefaults.MonitoringChunkWait);
        _outage = new OutageDetector(ratePps, NetworkTesterDefaults.OutageMinDuration);
        _raw = new HourlyChunkWriter<EchoSample>(
            MonitoringPseudoRun.IdFor(peer), SampleChunkKind.Echo, MonitoringPseudoRun.ChunkOrigin, samples => SampleChunkCodec.EncodeEcho([.. samples]));
    }

    public DeviceId Peer { get; }

    public string LocalName { get; }

    public string PeerName { get; }

    /// <summary>The rate this monitor asks for (10 pps, 1 pps when this side marks the link metered).</summary>
    public int RatePps { get; }

    /// <summary>The last segment the peer granted: its rate (1 pps when the peer marks the link metered), reasons and start.</summary>
    public GrantedSegment? LastGrant { get; private set; }

    /// <summary>Why the peer refused the last segment (its TestReject detail); null while it accepts.</summary>
    public string? Refusal { get; private set; }

    /// <summary>The segment loop ended: stopped, refused, or the link went away.</summary>
    public Task Completion => _loop ?? Task.CompletedTask;

    public void Start()
    {
        if (_loop is not null)
        {
            throw new InvalidOperationException("A pair monitor starts once.");
        }

        _writer = Task.Run(DrainAsync, CancellationToken.None);
        _loop = Task.Run(() => RunAsync(_stop.Token), CancellationToken.None);
    }

    /// <summary>
    /// Stops within about a second: <c>Stop{user, by: monitoring}</c> for each running segment, the runners end, every
    /// open minute is written now (partial, with <paramref name="label"/>), an open outage ends, the raw hour is flushed.
    /// </summary>
    public async Task StopAsync(string? label)
    {
        if (Interlocked.Exchange(ref _stopped, 1) != 0)
        {
            return;
        }

        await _stop.CancelAsync().ConfigureAwait(false);
        foreach (var segment in _active.Keys)
        {
            using var timeout = new CancellationTokenSource(NetworkTesterDefaults.StopWithin);
            await _context.Link.SendAsync(Peer, MessageTypes.Stop, new StopBody(StopReason.User, LocalName, Requester), segment, timeout.Token).ConfigureAwait(false);
        }

        Task[] running;
        lock (_lock)
        {
            running = [Completion, .. _segments];
        }

        await WithinAsync(Task.WhenAll(running), s_stopWithin).ConfigureAwait(false);
        lock (_lock)
        {
            foreach (var rollup in _builder.FlushAll(label))
            {
                Enqueue(() => WriteMinuteAsync(rollup));
            }

            EnqueueOutage(_outage.Close());
            if (_raw.Flush() is { } chunk)
            {
                Enqueue(() => _context.Runs.AppendChunkAsync(chunk, CancellationToken.None));
            }
        }

        _work.Writer.TryComplete();
        await WithinAsync(_writer ?? Task.CompletedTask, s_stopWithin).ConfigureAwait(false);
    }

    /// <summary>Once a second from the monitoring service: the minutes now due are written and shared.</summary>
    public void Tick(DateTimeOffset nowUtc)
    {
        lock (_lock)
        {
            foreach (var rollup in _builder.TakeFinished(nowUtc))
            {
                Enqueue(() => WriteMinuteAsync(rollup));
            }
        }
    }

    public void MarkUnderLoad(DateTimeOffset fromUtc)
    {
        lock (_lock)
        {
            _builder.MarkUnderLoad(fromUtc);
        }
    }

    public void EndUnderLoad(DateTimeOffset toUtc)
    {
        lock (_lock)
        {
            _builder.EndUnderLoad(toUtc);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync(null).ConfigureAwait(false);
        _stop.Dispose();
    }

    /// <summary>Finalised probes of a segment (the runner's once-a-second batch), placed by send time on the wall clock.</summary>
    internal void OnBatch(int segment, DateTimeOffset anchorUtc, long anchorNs, ReadOnlySpan<EchoSample> samples)
    {
        if (samples.IsEmpty)
        {
            return;
        }

        lock (_lock)
        {
            foreach (var sample in samples)
            {
                var sendUtc = anchorUtc.AddTicks((sample.SendNs - anchorNs) / TimeSpan.NanosecondsPerTick);
                _builder.Add(segment, sample, sendUtc);
                EnqueueOutage(_outage.Feed(sample, sendUtc));
            }

            if (_context.RawGate.KeepRawSamples)
            {
                var firstUtc = anchorUtc.AddTicks((samples[0].SendNs - anchorNs) / TimeSpan.NanosecondsPerTick);
                if (_raw.Add(samples.ToArray(), firstUtc) is { } chunk)
                {
                    Enqueue(() => _context.Runs.AppendChunkAsync(chunk, CancellationToken.None));
                }
            }
        }
    }

    /// <summary>A segment's builder number, for tests that feed <see cref="OnBatch"/> without a runner.</summary>
    internal int StartSegmentForTest()
    {
        lock (_lock)
        {
            return _builder.StartSegment();
        }
    }

    internal void OnResponderChunk(int segment, ResultBody result, DateTimeOffset segmentStartUtc)
    {
        ArgumentNullException.ThrowIfNull(result);
        var covers = result.Last == false ? segmentStartUtc.AddMinutes((result.Chunk ?? 0) + 1) : DateTimeOffset.MaxValue;
        lock (_lock)
        {
            _builder.AddResponderChunk(segment, result.Responder.FirstSeq, result.Responder.ReceivedBitmap, covers);
        }
    }

    private static async Task WithinAsync(Task task, TimeSpan limit) =>
        await Task.WhenAny(task, Task.Delay(limit, CancellationToken.None)).ConfigureAwait(false);

    private async Task RunAsync(CancellationToken ct)
    {
        try
        {
            await PrepareAsync(ct).ConfigureAwait(false);
            var now = _context.Time.GetUtcNow();
            var start = _context.FirstStartDelay is { } delay ? now + delay : MonitoringSegmentPlanner.FirstStart(now, _phase);
            var grant = await RequestAsync(start, firstSegment: true, ct).ConfigureAwait(false);
            while (grant is not null)
            {
                await DelayUntilAsync(grant.StartUtc - NetworkTesterDefaults.MonitoringStartLead, ct).ConfigureAwait(false);
                if (!await _context.Link.SendAsync(Peer, MessageTypes.Start, new StartBody(), grant.Segment, ct).ConfigureAwait(false))
                {
                    LogLinkLost(_context.Logger, Peer);
                    return;
                }

                await DelayUntilAsync(grant.StartUtc, ct).ConfigureAwait(false);
                var running = RunSegmentAsync(grant, ct);
                lock (_lock)
                {
                    _segments.RemoveAll(t => t.IsCompleted);
                    _segments.Add(running);
                }

                await DelayUntilAsync(grant.EndUtc - NetworkTesterDefaults.MonitoringNextSegmentLead, ct).ConfigureAwait(false);
                var next = await RequestAsync(grant.EndUtc, firstSegment: false, ct).ConfigureAwait(false);
                if (next is null)
                {
                    await running.ConfigureAwait(false);
                }

                grant = next;
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            LogStopped(_context.Logger, Peer);
        }
    }

    /// <summary>G5 seed (the last minutes already stored) and the pair's pseudo-run row (G8), once.</summary>
    private async Task PrepareAsync(CancellationToken ct)
    {
        var now = _context.Time.GetUtcNow();
        var recent = await _context.Rollups.ListAsync(Peer, now.AddMinutes(-3), now.AddMinutes(1), ct).ConfigureAwait(false);
        lock (_lock)
        {
            _builder.Seed(recent);
        }

        if (await _context.Runs.GetAsync(MonitoringPseudoRun.IdFor(Peer), ct).ConfigureAwait(false) is null)
        {
            await _context.Runs.CreateAsync(MonitoringPseudoRun.Create(Peer, LocalName, now), ct).ConfigureAwait(false);
        }
    }

    private async Task<Grant?> RequestAsync(DateTimeOffset startUtc, bool firstSegment, CancellationToken ct)
    {
        var end = _context.SegmentLength is { } length ? startUtc + length : MonitoringSegmentPlanner.SegmentEnd(startUtc, _phase);
        var spec = MonitoringSegmentPlanner.SpecFor(RatePps, startUtc, end, firstSegment);
        var segment = RunId.New();
        var body = new TestRequestBody(PhaseKind.Latency, spec, ProfileKind.Monitoring, new RequestedByDto(Requester, LocalName), Preflight: false, startUtc);
        var reply = await _context.Link.RequestSegmentAsync(Peer, segment, body, ct).ConfigureAwait(false);
        try
        {
            switch (reply?.Type)
            {
                case MessageTypes.TestAccept:
                    var accept = MessageSerializer.Unwrap<TestAcceptBody>(reply);
                    if (accept.Granted is not UdpEchoSpec granted || accept.SessionToken.Length == 0)
                    {
                        Refusal = $"{PeerName} granted something other than a monitoring echo";
                        return null;
                    }

                    Refusal = null;
                    LastGrant = new GrantedSegment(granted.RatePps, accept.GrantReasons, startUtc);
                    return new Grant(segment, accept, granted, startUtc, startUtc + granted.Duration);
                case MessageTypes.TestReject:
                    var reject = MessageSerializer.Unwrap<TestRejectBody>(reply);
                    Refusal = reject.Detail;
                    LogRefused(_context.Logger, Peer, reject.Reason, reject.Detail);
                    return null;
                case MessageTypes.Error:
                    Refusal = MessageSerializer.Unwrap<ErrorBody>(reply).Code;
                    return null;
                default:
                    LogLinkLost(_context.Logger, Peer);
                    return null;
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            Refusal = $"{PeerName} answered with a frame that does not decode";
            return null;
        }
    }

    private async Task RunSegmentAsync(Grant grant, CancellationToken ct)
    {
        if (_context.Link.RemoteAddressOf(Peer) is not { } address)
        {
            return;
        }

        int segment;
        lock (_lock)
        {
            segment = _builder.StartSegment();
        }

        // The echo input of the Reachable column starts with the first segment, not while the first boundary is awaited.
        if (_context.Board.EchoOf(Peer) is null)
        {
            _context.Board.SetEchoActive(Peer, _context.Time.GetUtcNow());
        }

        var final = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _active[grant.Segment] = stop;
        var subscription = _context.Link.Subscribe(grant.Segment, frame => OnSegmentFrame(segment, grant, frame, final, stop));
        try
        {
            var session = new MonitoringTestSession(grant.Segment, grant.Accept, address, LocalName, PeerName, _context.Clock);
            var progress = new SegmentProgress(this, segment, _context.Time.GetUtcNow(), _context.Clock.NowNs());
            await _context.RunSegment(grant.Spec, session, progress, stop.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            LogStopped(_context.Logger, Peer);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A socket or runner fault ends this segment only; the next one is requested on time.
            var error = ex.GetType().Name;
            LogSegmentFailed(_context.Logger, Peer, error, ex);
        }
        finally
        {
            _active.TryRemove(grant.Segment, out _);
        }

        try
        {
            // The responder's final Result comes after the late threshold: its seqs place the last minute's losses.
            if (!ct.IsCancellationRequested)
            {
                await final.Task.WaitAsync(NetworkTesterDefaults.EchoLateThreshold + NetworkTesterDefaults.MonitoringChunkWait, _context.Time, ct).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
        {
            LogNoFinalResult(_context.Logger, Peer);
        }
        finally
        {
            subscription.Dispose();
            lock (_lock)
            {
                _builder.EndSegment(segment);
            }
        }
    }

    private void OnSegmentFrame(int segment, Grant grant, Envelope frame, TaskCompletionSource final, CancellationTokenSource stop)
    {
        try
        {
            switch (frame.Type)
            {
                case MessageTypes.Result:
                    var result = MessageSerializer.Unwrap<ResultBody>(frame);
                    if (result.Test == TestKind.UdpEcho)
                    {
                        OnResponderChunk(segment, result, grant.StartUtc);
                        if (result.Last != false)
                        {
                            final.TrySetResult();
                        }
                    }

                    break;
                case MessageTypes.Stop:
                    // The responder ended the segment (its app is closing): stop sending into nothing.
                    MessageSerializer.Unwrap<StopBody>(frame);
                    stop.Cancel();
                    break;
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or ObjectDisposedException)
        {
            var error = ex.GetType().Name;
            LogBadFrame(_context.Logger, Peer, frame.Type, error);
        }
    }

    private async Task DelayUntilAsync(DateTimeOffset targetUtc, CancellationToken ct)
    {
        var wait = targetUtc - _context.Time.GetUtcNow();
        if (wait > TimeSpan.Zero)
        {
            await Task.Delay(wait, _context.Time, ct).ConfigureAwait(false);
        }
    }

    private async Task WriteMinuteAsync(MinuteRollup rollup)
    {
        await _context.Rollups.AppendAsync(rollup, CancellationToken.None).ConfigureAwait(false);
        await _onMinute(rollup).ConfigureAwait(false);
    }

    private void EnqueueOutage(OutageDetector.OutageEvent? outage)
    {
        if (outage is not { } e)
        {
            return;
        }

        Enqueue(e.Opened
            ? () => _context.Gaps.OpenAsync(Peer, GapKind.Outage, e.AtUtc, null, CancellationToken.None)
            : () => _context.Gaps.CloseAsync(Peer, GapKind.Outage, e.AtUtc, CancellationToken.None));
    }

    private void Enqueue(Func<Task> work) => _work.Writer.TryWrite(work);

    private async Task DrainAsync()
    {
        await foreach (var work in _work.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            try
            {
                await work().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // Engine cannot name the store's exception types; one lost write never stops monitoring.
                var error = ex.GetType().Name;
                LogWriteFailed(_context.Logger, Peer, error, ex);
            }
        }
    }

    [LoggerMessage(EventId = 14030, Level = LogLevel.Information, Message = "Monitoring of {Peer} stopped")]
    private static partial void LogStopped(ILogger logger, DeviceId peer);

    [LoggerMessage(EventId = 14031, Level = LogLevel.Information, Message = "Monitoring of {Peer}: the peer refused a segment ({Reason}: {Detail})")]
    private static partial void LogRefused(ILogger logger, DeviceId peer, Domain.Limits.TestRejectReason reason, string detail);

    [LoggerMessage(EventId = 14032, Level = LogLevel.Information, Message = "Monitoring of {Peer}: no peer link for the next segment")]
    private static partial void LogLinkLost(ILogger logger, DeviceId peer);

    [LoggerMessage(EventId = 14033, Level = LogLevel.Warning, Message = "Monitoring of {Peer}: a segment failed ({Error})")]
    private static partial void LogSegmentFailed(ILogger logger, DeviceId peer, string error, Exception exception);

    [LoggerMessage(EventId = 14034, Level = LogLevel.Debug, Message = "Monitoring of {Peer}: no final Result for a segment; its last minute's loss direction may be unknown")]
    private static partial void LogNoFinalResult(ILogger logger, DeviceId peer);

    [LoggerMessage(EventId = 14035, Level = LogLevel.Warning, Message = "Monitoring of {Peer}: a {Type} frame was dropped ({Error})")]
    private static partial void LogBadFrame(ILogger logger, DeviceId peer, string type, string error);

    [LoggerMessage(EventId = 14036, Level = LogLevel.Warning, Message = "Monitoring of {Peer}: a store write failed ({Error})")]
    private static partial void LogWriteFailed(ILogger logger, DeviceId peer, string error, Exception exception);

    /// <summary>What the peer granted for a segment, as the service and tests read it.</summary>
    internal sealed record GrantedSegment(int RatePps, IReadOnlyList<string> Reasons, DateTimeOffset StartUtc);

    /// <summary>One granted segment: its run id, the peer's TestAccept, the granted echo and its wall-clock span.</summary>
    private sealed record Grant(RunId Segment, TestAcceptBody Accept, UdpEchoSpec Spec, DateTimeOffset StartUtc, DateTimeOffset EndUtc);

    /// <summary>The runner's reports for one segment: echoes keep the pair "heard", batches feed the minutes.</summary>
    private sealed class SegmentProgress(PairMonitor owner, int segment, DateTimeOffset anchorUtc, long anchorNs) : IProgress<RunSample>
    {
        public void Report(RunSample value)
        {
            switch (value)
            {
                case RunSample.EchoSecond { Interval.Received: > 0 }:
                    owner._context.Board.ReportEcho(owner.Peer, owner._context.Time.GetUtcNow());
                    break;
                case RunSample.EchoBatch batch:
                    owner.OnBatch(segment, anchorUtc, anchorNs, batch.Samples);
                    break;
            }
        }
    }
}
