using System.Buffers.Binary;
using System.Net.Sockets;
using System.Security.Cryptography;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.HostMetrics;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Runners.UdpEcho;

/// <summary>
/// The initiator's send/receive core of one echo stream (FEATURES 2.3.1): a dedicated send thread ("nt-echo-send",
/// Highest) paced by <see cref="SendScheduler"/>, a dedicated receive thread ("nt-echo-recv", Highest) polling the
/// connected socket every 50 ms, both allocation-free per packet; once a second the receive thread reports the live
/// <see cref="RunSample.EchoSecond"/> and the finalised probes (<see cref="RunSample.EchoBatch"/>). The thread names
/// are a contract for PRP 13 (pacing-thread exemption); PRP 14's monitoring reuses this core without the measurement
/// mode (a null factory).
/// </summary>
internal sealed class EchoProbeStream
{
    public const string SendThreadName = "nt-echo-send";
    public const string ReceiveThreadName = "nt-echo-recv";

    private const long NanosecondsPerSecond = 1_000_000_000;
    private const int PollMicroseconds = 50_000;
    private const int MaxBatch = 64;

    private readonly UdpEchoSpec _spec;
    private readonly ITestSession _session;
    private readonly IDatagramChannel _channel;
    private readonly IPreciseWaiterFactory _waiters;
    private readonly IProcessTimingPolicy _timing;
    private readonly MeasurementModeScope.Factory? _measurementMode;
    private readonly PacingCpuMeter _pacing;
    private readonly IProgress<RunSample> _progress;
    private readonly IMonotonicClock _clock;
    private readonly DateTimeOffset _startUtc;
    private readonly long _totalProbes;
    private readonly long _originNs;
    private readonly ulong _poissonSeed;
    private readonly int _maxProbeBytes;
    private ScheduleDriftStats _drift;
    private long _lastSendNs;
    private int _sendDone;
    private long _stopNs = -1;
    private long _nextTickNs;
    private int _secondCursor;
    private int _batchCursor;
    private int _nextSecond;
    private double _jitter;
    private double? _previousRttMs;
    private long _liveSent;
    private long _liveReceived;

    public EchoProbeStream(
        UdpEchoSpec spec,
        ITestSession session,
        IDatagramChannel channel,
        IPreciseWaiterFactory waiters,
        IProcessTimingPolicy timing,
        MeasurementModeScope.Factory? measurementMode,
        PacingCpuMeter pacing,
        IProgress<RunSample> progress,
        DateTimeOffset startUtc,
        int smallBytes,
        int largeBytes,
        long totalProbes)
    {
        _spec = spec;
        _session = session;
        _channel = channel;
        _waiters = waiters;
        _timing = timing;
        _measurementMode = measurementMode;
        _pacing = pacing;
        _progress = progress;
        _clock = session.Clock;
        _startUtc = startUtc;
        _totalProbes = totalProbes;
        _maxProbeBytes = Math.Max(smallBytes, largeBytes);
        Span<byte> random = stackalloc byte[sizeof(uint) + sizeof(ulong)];
        RandomNumberGenerator.Fill(random);
        var firstSeq = BinaryPrimitives.ReadUInt32BigEndian(random);
        _poissonSeed = BinaryPrimitives.ReadUInt64BigEndian(random[sizeof(uint)..]);
        Recorder = new EchoRecorder((int)totalProbes, firstSeq, smallBytes, largeBytes, ToNs(spec.LateThreshold));
        _originNs = _clock.NowNs();
        _nextTickNs = _originNs + NanosecondsPerSecond;
    }

    public EchoRecorder Recorder { get; }

    public ScheduleDriftStats Drift => _drift;

    /// <summary>When Stop arrived (−1 = it did not).</summary>
    public long StopNs => Interlocked.Read(ref _stopNs);

    public long OriginNs => _originNs;

    /// <summary>Both threads; completes when both have exited (faults with the first thread exception).</summary>
    public Task RunAsync(CancellationToken ct)
    {
        var send = DedicatedThread.Run(SendThreadName, () => SendLoop(ct));
        var receive = DedicatedThread.Run(ReceiveThreadName, () => ReceiveLoop(ct));
        return Task.WhenAll(send, receive);
    }

    /// <summary>Every probe sent so far as a sample, with its final status.</summary>
    public EchoSample[] FinalSamples()
    {
        var sent = Recorder.Sent;
        var samples = new EchoSample[sent];
        for (var i = 0; i < sent; i++)
        {
            samples[i] = Recorder.Sample(i, StopNs);
        }

        return samples;
    }

    /// <summary>After the threads: the seconds and probes not reported yet, with their final statuses.</summary>
    public void ReportRemainder()
    {
        var sent = Recorder.Sent;
        EmitSeconds(sent, long.MaxValue, StopNs);
        EmitBatch(sent, StopNs);
    }

    private static long ToNs(TimeSpan span) => span.Ticks * TimeSpan.NanosecondsPerTick;

    /// <summary>The send thread: no allocation per packet (one buffer, stack batch, pre-sized recorder).</summary>
    private void SendLoop(CancellationToken ct)
    {
        _timing.OptOutCurrentThread();
        using var mode = _measurementMode?.Enter();
        using var waiter = _waiters.Create(SendScheduler.SpinWindowFor(_spec.RatePps));
        using var writer = new EchoProbeWriter(_session.Token, _session.MacKey.Span, Xoshiro256.CreateRandom());
        var scheduler = new SendScheduler(_clock, waiter, _spec.Schedule, _spec.RatePps, _originNs, _poissonSeed);
        var buffer = GC.AllocateUninitializedArray<byte>(_maxProbeBytes, pinned: true);
        Span<long> due = stackalloc long[MaxBatch];
        var recorder = Recorder;
        long index = 0;

        // PRP 13 G5: this thread spins by design; its own CPU goes to the pacing meter about once a second.
        _pacing.ReportFromCurrentThread(SendThreadName);
        var nextPacingNs = _originNs + NanosecondsPerSecond;
        try
        {
            while (index < _totalProbes)
            {
                var count = scheduler.WaitNextBatch(due, ct);
                if (count == 0)
                {
                    break;
                }

                for (var k = 0; k < count && index < _totalProbes; k++, index++)
                {
                    var large = _spec.LargeEvery > 0 && index % _spec.LargeEvery == _spec.LargeEvery - 1;
                    var warmup = index < _spec.WarmupProbes;
                    var packet = buffer.AsSpan(0, large ? recorder.LargeBytes : recorder.SmallBytes);
                    var flags = (large ? ProbeFlags.Large : ProbeFlags.None) | (warmup ? ProbeFlags.Warmup : ProbeFlags.None);
                    var seq = unchecked(recorder.FirstSeq + (uint)index);
                    var sendNs = _clock.NowNs();
                    recorder.OnSending((int)index, sendNs, large, warmup, _session.Load.CurrentLoad);
                    writer.Write(packet, seq, flags, sendNs);
                    _channel.Send(packet, out var error);
                    if (error == SocketError.MessageSize)
                    {
                        recorder.MarkSendFailed((int)index);
                    }

                    scheduler.RecordSent(due[k], sendNs);
                }

                if (_clock.NowNs() >= nextPacingNs)
                {
                    _pacing.ReportFromCurrentThread(SendThreadName);
                    nextPacingNs += NanosecondsPerSecond;
                }
            }
        }
        finally
        {
            _drift = scheduler.GetDrift();
            Interlocked.Exchange(ref _lastSendNs, _clock.NowNs());
            Volatile.Write(ref _sendDone, 1);
        }
    }

    /// <summary>
    /// The receive thread: a normal end waits until the last send + the late threshold (no probe in flight, M-4); Stop
    /// ends it within one poll. Every echo is checked (header, reply flag, token, echo MAC) before it is recorded.
    /// </summary>
    private void ReceiveLoop(CancellationToken ct)
    {
        _timing.OptOutCurrentThread();
        var rx = GC.AllocateUninitializedArray<byte>(UdpDataPort.ReceiveBufferBytes, pinned: true);
        using var mac = new ProbeMac(_session.MacKey.Span);
        var token = _session.Token;
        var recorder = Recorder;
        var lateNs = recorder.LateThresholdNs;
        while (true)
        {
            if (ct.IsCancellationRequested)
            {
                Interlocked.CompareExchange(ref _stopNs, _clock.NowNs(), -1);
                return;
            }

            if (Volatile.Read(ref _sendDone) == 1 && _clock.NowNs() >= Interlocked.Read(ref _lastSendNs) + lateNs)
            {
                return;
            }

            if (!_channel.WaitReadable(PollMicroseconds))
            {
                Tick();
                continue;
            }

            var length = _channel.Receive(rx, out var error);
            var receiveNs = _clock.NowNs();
            if (error != SocketError.Success || length < ProbeLimits.HeaderBytes)
            {
                recorder.CountBadEcho();
            }
            else
            {
                var echo = rx.AsSpan(0, length);
                if (!ProbeCodec.TryRead(echo, out var header)
                    || header.Type != ProbeType.Echo
                    || (header.Flags & ProbeFlags.IsReply) == 0
                    || !header.Token.Equals(token))
                {
                    recorder.CountBadEcho();
                }
                else if (!mac.VerifyEchoMac(echo))
                {
                    recorder.CountBadMac();
                }
                else
                {
                    recorder.OnEcho(header.Seq, receiveNs, header.TurnaroundNs, header.ResponderReceiveNs);
                }
            }

            Tick();
        }
    }

    /// <summary>Once a second on the receive thread: the live chart's seconds (1 s grace for echoes) and the settled probes.</summary>
    private void Tick()
    {
        var now = _clock.NowNs();
        if (now < _nextTickNs)
        {
            return;
        }

        _nextTickNs = now + NanosecondsPerSecond;
        var sent = Recorder.Sent;
        EmitSeconds(sent, now - NanosecondsPerSecond, -1);
        var settled = _batchCursor;
        while (settled < sent && Recorder.SendNsAt(settled) + Recorder.LateThresholdNs < now)
        {
            settled++;
        }

        EmitBatch(settled, -1);
    }

    /// <summary>
    /// Reports each whole second (by send time from the origin) that ended before <paramref name="untilNs"/>: its
    /// <see cref="SecondInterval"/> (J carried across seconds, J₀ excluded, M-11) and the cumulative live counters.
    /// </summary>
    private void EmitSeconds(int sent, long untilNs, long stopNs)
    {
        while (_secondCursor < sent)
        {
            var second = _nextSecond;
            var secondEnd = _originNs + ((second + 1L) * NanosecondsPerSecond);
            if (secondEnd > untilNs && untilNs != long.MaxValue)
            {
                return;
            }

            var end = _secondCursor;
            while (end < sent && Recorder.SendNsAt(end) < secondEnd)
            {
                end++;
            }

            var samples = new EchoSample[end - _secondCursor];
            for (var i = 0; i < samples.Length; i++)
            {
                samples[i] = Recorder.Sample(_secondCursor + i, stopNs);
            }

            double? jitterEnd = null, jitterWorst = null;
            foreach (var sample in samples)
            {
                if (HeadlineEcho.IsUsable(sample, SizeClass.Small))
                {
                    var rttMs = sample.NetworkRttNs!.Value / 1_000_000.0;
                    if (_previousRttMs is { } previous)
                    {
                        _jitter = RttJitterEstimator.Step(_jitter, previous, rttMs);
                        jitterEnd = _jitter;
                        jitterWorst = Math.Max(jitterWorst ?? 0, _jitter);
                    }

                    _previousRttMs = rttMs;
                }
            }

            var interval = IntervalAggregator.Second(second, _startUtc.AddSeconds(second), samples, jitterEnd, jitterWorst);
            _liveSent += interval.Sent;
            _liveReceived += interval.Received;
            var counters = new LiveCounters(_liveSent, _liveReceived, _liveSent - _liveReceived, 0, Recorder.DuplicateCount, sent - end);
            _progress.Report(new RunSample.EchoSecond(interval, counters));
            _secondCursor = end;
            _nextSecond++;
        }
    }

    private void EmitBatch(int settled, long stopNs)
    {
        if (settled <= _batchCursor)
        {
            return;
        }

        var batch = new EchoSample[settled - _batchCursor];
        for (var i = 0; i < batch.Length; i++)
        {
            batch[i] = Recorder.Sample(_batchCursor + i, stopNs);
        }

        _batchCursor = settled;
        _progress.Report(new RunSample.EchoBatch(batch));
    }
}
