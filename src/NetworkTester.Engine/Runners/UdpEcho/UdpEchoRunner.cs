using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.HostMetrics;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Runners.UdpEcho;

/// <summary>
/// The initiator half of the UDP echo test (FEATURES 2.3.1), keyed <see cref="TestKind.UdpEcho"/>: probes at the granted
/// rate on a connected socket with DF set, every <c>LargeEvery</c>-th (i % 10 == 9) 1,300 B clamped to the family
/// maximum with <see cref="ProbeFlags.Large"/>, the first <c>WarmupProbes</c> flagged <see cref="ProbeFlags.Warmup"/>.
/// A normal end waits the late threshold after the last send; Stop ends within one 50 ms poll and marks what is still
/// within the threshold <c>InFlightAtStop</c>. Returns raw samples only (PRP 03 analyses, through the output).
/// </summary>
public sealed partial class UdpEchoRunner : ITestRunner
{
    private const int MaxProbes = 100_000_000;

    private readonly IUdpSocketOptions _socketOptions;
    private readonly IPreciseWaiterFactory _waiters;
    private readonly IProcessTimingPolicy _timing;
    private readonly MeasurementModeScope.Factory _measurementMode;
    private readonly TestTrafficMeter _traffic;
    private readonly PacingCpuMeter _pacing;
    private readonly TimeProvider _time;
    private readonly ILogger<UdpEchoRunner> _logger;
    private readonly Func<IPEndPoint, IDatagramChannel> _openChannel;

    public UdpEchoRunner(
        IUdpSocketOptions socketOptions,
        IPreciseWaiterFactory waiters,
        IProcessTimingPolicy timing,
        MeasurementModeScope.Factory measurementMode,
        TestTrafficMeter traffic,
        PacingCpuMeter pacing,
        TimeProvider time,
        ILogger<UdpEchoRunner> logger)
        : this(socketOptions, waiters, timing, measurementMode, traffic, pacing, time, logger, null)
    {
    }

    /// <summary>Tests replace the socket (<see cref="IDatagramChannel"/>) to force send errors or count allocations.</summary>
    internal UdpEchoRunner(
        IUdpSocketOptions socketOptions,
        IPreciseWaiterFactory waiters,
        IProcessTimingPolicy timing,
        MeasurementModeScope.Factory measurementMode,
        TestTrafficMeter traffic,
        PacingCpuMeter pacing,
        TimeProvider time,
        ILogger<UdpEchoRunner> logger,
        Func<IPEndPoint, IDatagramChannel>? openChannel)
    {
        ArgumentNullException.ThrowIfNull(socketOptions);
        ArgumentNullException.ThrowIfNull(waiters);
        ArgumentNullException.ThrowIfNull(timing);
        ArgumentNullException.ThrowIfNull(measurementMode);
        ArgumentNullException.ThrowIfNull(traffic);
        ArgumentNullException.ThrowIfNull(pacing);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(logger);
        _socketOptions = socketOptions;
        _waiters = waiters;
        _timing = timing;
        _measurementMode = measurementMode;
        _traffic = traffic;
        _pacing = pacing;
        _time = time;
        _logger = logger;
        _openChannel = openChannel ?? (peer => new SocketDatagramChannel(peer, _socketOptions));
    }

    public TestKind Kind => TestKind.UdpEcho;

    /// <summary>The large probe of a family: the spec's size (1,300 B by default) clamped to the family's echo maximum (P-8.2).</summary>
    public static int LargeProbeBytes(UdpEchoSpec spec, AddressFamily family)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return Math.Clamp(spec.LargePayloadBytes, ProbeLimits.HeaderBytes, EchoMax(family));
    }

    public static int SmallProbeBytes(UdpEchoSpec spec, AddressFamily family)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return Math.Clamp(spec.SmallPayloadBytes, ProbeLimits.HeaderBytes, EchoMax(family));
    }

    /// <summary>⌈duration × rate⌉: 1,500 probes for a 30 s Quick check at 50 pps.</summary>
    public static long ProbeCount(UdpEchoSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return (long)Math.Ceiling(spec.Duration.TotalSeconds * spec.RatePps);
    }

    public Task<TestRunnerOutput> RunAsync(TestSpec granted, ITestSession session, IProgress<RunSample> progress, CancellationToken ct) =>
        RunCoreAsync(granted, session, progress, holdMeasurementMode: true, ct);

    /// <summary>
    /// PRP 14: one monitoring segment through the same send/receive core, but without the measurement mode: monitoring
    /// alone never keeps the PC awake or changes the GC mode (keep-awake is for runs only).
    /// </summary>
    internal Task<TestRunnerOutput> RunMonitoringAsync(UdpEchoSpec granted, ITestSession session, IProgress<RunSample> progress, CancellationToken ct) =>
        RunCoreAsync(granted, session, progress, holdMeasurementMode: false, ct);

    private async Task<TestRunnerOutput> RunCoreAsync(TestSpec granted, ITestSession session, IProgress<RunSample> progress, bool holdMeasurementMode, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(progress);
        if (granted is not UdpEchoSpec spec)
        {
            throw new ArgumentException("The echo runner runs UdpEcho specs only.", nameof(granted));
        }

        var total = ProbeCount(spec);
        if (spec.RatePps <= 0 || total is <= 0 or > MaxProbes || spec.LateThreshold <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(granted), "The granted echo spec has no probes to send.");
        }

        if (spec.Dscp != NetworkTesterDefaults.EchoDscp)
        {
            // The MVP's probes carry DSCP 0 only (presets are engine-only, PRP 09 §3): never record a DSCP not sent.
            throw new ArgumentOutOfRangeException(nameof(granted), "The echo runner sends best-effort probes (DSCP 0) only.");
        }

        var family = session.PeerAddress.AddressFamily;
        var small = SmallProbeBytes(spec, family);
        var large = LargeProbeBytes(spec, family);
        var startUtc = _time.GetUtcNow();
        using var channel = _openChannel(new IPEndPoint(session.PeerAddress, session.PeerDataPort));
        var metered = new TrafficCountingProgress(progress, _traffic);
        var stream = new EchoProbeStream(spec, session, channel, _waiters, _timing, holdMeasurementMode ? _measurementMode : null, _pacing, metered, startUtc, small, large, total);
        await stream.RunAsync(ct).ConfigureAwait(false);
        stream.ReportRemainder();

        var drift = stream.Drift;
        LogFinished(_logger, session.RunId, stream.Recorder.Sent, stream.Recorder.Received, drift.LateCount, drift.P99DriftNs / 1_000, stream.Recorder.BadMacs, stream.Recorder.BadEchoes);
        return new UdpEchoRunnerOutput(
            spec,
            stream.FinalSamples(),
            stream.Recorder.FirstSeq,
            stream.Recorder.Duplicates(),
            startUtc,
            1_000_000_000L / spec.RatePps,
            drift,
            stream.Recorder.BadMacs);
    }

    private static int EchoMax(AddressFamily family) =>
        family == AddressFamily.InterNetworkV6 ? ProbeLimits.EchoMaxIPv6 : ProbeLimits.EchoMaxIPv4;

    [LoggerMessage(EventId = 9120, Level = LogLevel.Information, Message = "Run {RunId}: echo sent {Sent}, echoed {Received}, sent late {Late}, drift p99 {DriftP99Us} µs, bad echo MACs {BadMacs}, other bad echoes {BadEchoes}")]
    private static partial void LogFinished(ILogger logger, RunId runId, int sent, long received, long late, long driftP99Us, long badMacs, long badEchoes);
}
