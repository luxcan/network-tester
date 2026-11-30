using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Runners.PathMtu;

/// <summary>
/// The initiator half of Find MTU (FEATURES 2.3.8, M-14), keyed <see cref="TestKind.PathMtu"/>. On its own connected
/// UDP socket (DF on, Winsock resets off) and its own thread ("nt-mtu"): forward = the DF binary search towards the
/// responder's data port (<see cref="MtuSearch"/> through <see cref="MtuProber"/>), then on IPv4, when the path is below
/// the ceiling, one non-DF 1,472 B probe (3 tries, DF restored after) to see whether fragments pass; reverse = announce
/// this endpoint and answer the responder's probes (<see cref="ReverseMtuAnswerer"/>). Never relies on ICMP; a local
/// "message too large" is the PMTU cache (G1), never loss. Returns the raw steps only (PRP 03 analyses them).
/// </summary>
public sealed partial class PathMtuRunner : ITestRunner
{
    public const string ThreadName = "nt-mtu";
    private const long SpinWindowNs = 0;

    private readonly IUdpSocketOptions _socketOptions;
    private readonly IPreciseWaiterFactory _waiters;
    private readonly TimeProvider _time;
    private readonly ILogger<PathMtuRunner> _logger;
    private readonly Func<IPEndPoint, IDatagramChannel> _openChannel;

    public PathMtuRunner(IUdpSocketOptions socketOptions, IPreciseWaiterFactory waiters, TimeProvider time, ILogger<PathMtuRunner> logger)
        : this(socketOptions, waiters, time, logger, null)
    {
    }

    /// <summary>Tests replace the socket (<see cref="IDatagramChannel"/>) to force <c>MessageSize</c> or silence.</summary>
    internal PathMtuRunner(IUdpSocketOptions socketOptions, IPreciseWaiterFactory waiters, TimeProvider time, ILogger<PathMtuRunner> logger, Func<IPEndPoint, IDatagramChannel>? openChannel)
    {
        ArgumentNullException.ThrowIfNull(socketOptions);
        ArgumentNullException.ThrowIfNull(waiters);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(logger);
        _socketOptions = socketOptions;
        _waiters = waiters;
        _time = time;
        _logger = logger;
        _openChannel = openChannel ?? (peer => new SocketDatagramChannel(peer, _socketOptions));
    }

    public TestKind Kind => TestKind.PathMtu;

    public async Task<TestRunnerOutput> RunAsync(TestSpec granted, ITestSession session, IProgress<RunSample> progress, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(progress);
        if (granted is not PathMtuSpec spec)
        {
            throw new ArgumentException("The MTU runner runs PathMtu specs only.", nameof(granted));
        }

        var family = session.PeerAddress.AddressFamily;
        Validate(spec, family);
        var startUtc = _time.GetUtcNow();
        var steps = new List<MtuProbeResult>();
        using var channel = _openChannel(new IPEndPoint(session.PeerAddress, session.PeerDataPort));
        try
        {
            await DedicatedThread.Run(ThreadName, () => Run(spec, session, channel, steps, progress, ct)).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Stop: the tries made so far are the partial result (ITestRunner).
            LogStopped(_logger, session.RunId, steps.Count);
        }

        var output = new PathMtuRunnerOutput(spec, [.. steps], startUtc, _time.GetUtcNow());
        var largest = MtuProber.LargestAcked(output.Steps);
        LogFinished(_logger, session.RunId, spec.Direction, output.Steps.Length, largest);
        return output;
    }

    /// <summary>The granted spec must fit the peer's family and the MTU probe bounds (a hostile grant is refused, never sent).</summary>
    private static void Validate(PathMtuSpec spec, AddressFamily family)
    {
        var expected = family == AddressFamily.InterNetworkV6 ? IpVersion.IPv6 : IpVersion.IPv4;
        if (spec.AddressFamily != expected
            || !ProbeLimits.IsValidLength(ProbeType.Mtu, family, spec.FloorBytes)
            || !ProbeLimits.IsValidLength(ProbeType.Mtu, family, spec.CeilingBytes)
            || spec.CeilingBytes < spec.FloorBytes
            || spec.TriesPerSize is <= 0 or > NetworkTesterDefaults.MaxMtuTriesPerSize
            || spec.PerTryTimeout <= TimeSpan.Zero
            || spec.PerTryTimeout > NetworkTesterDefaults.MaxMtuPerTryTimeout)
        {
            throw new ArgumentOutOfRangeException(nameof(spec), "The granted MTU spec does not fit this peer's address family or the probe bounds.");
        }
    }

    private void Run(PathMtuSpec spec, ITestSession session, IDatagramChannel channel, List<MtuProbeResult> steps, IProgress<RunSample> progress, CancellationToken ct)
    {
        using var mac = new ProbeMac(session.MacKey.Span);
        using var waiter = _waiters.Create(SpinWindowNs);
        var padding = Xoshiro256.CreateRandom();
        var firstSeq = (uint)padding.NextUInt64();
        var writer = new MtuProbeWriter(session.Token, mac, padding);
        void Report(MtuProbeResult step) => progress.Report(new RunSample.MtuStep(step));

        if (spec.Direction == TestDirection.ResponderToInitiator)
        {
            var answerer = new ReverseMtuAnswerer(channel, session.Token, mac, writer, session.Clock);
            var budget = MtuProber.ToNs(GrantedDuration.Of(spec) + NetworkTesterDefaults.DeadManExtra);
            steps.AddRange(answerer.Run(spec, firstSeq, budget, Report, ct));
            if (answerer.SendFailures > 0)
            {
                LogReverseSendFailures(_logger, session.RunId, answerer.SendFailures);
            }

            ct.ThrowIfCancellationRequested();
            return;
        }

        var transport = new ChannelMtuTransport(channel, session.Token, mac, session.Clock);
        var prober = new MtuProber(transport, writer, waiter, session.Clock, TestDirection.InitiatorToResponder, firstSeq, NetworkTesterDefaults.MtuProbeSpacing);
        var search = prober.Search(spec, steps, Report, ct);
        if (channel.Family == AddressFamily.InterNetwork && search.LargestPassing is { } largest && largest < spec.CeilingBytes)
        {
            FragmentCheck(spec, channel, prober, steps, Report, ct);
        }
    }

    /// <summary>
    /// IPv4 only (G9) and only below the ceiling (at 1,500 the question does not arise): one 1,472 B probe without DF on
    /// this runner's OWN socket (never the shared data socket, G3), then DF back on whatever happened.
    /// </summary>
    private static void FragmentCheck(PathMtuSpec spec, IDatagramChannel channel, MtuProber prober, List<MtuProbeResult> steps, Action<MtuProbeResult> report, CancellationToken ct)
    {
        var before = steps.Count;
        channel.SetDontFragment(false);
        try
        {
            prober.Probe(NetworkTesterDefaults.MtuCeilingPayloadIPv4, ProbeFlags.NoDf, spec.TriesPerSize, MtuProber.ToNs(spec.PerTryTimeout), steps, ct);
        }
        finally
        {
            channel.SetDontFragment(true);
        }

        for (var i = before; i < steps.Count; i++)
        {
            report(steps[i]);
        }
    }

    [LoggerMessage(EventId = 9150, Level = LogLevel.Information, Message = "Run {RunId}: Find MTU {Direction}: {Steps} tries, largest acknowledged {Largest} B")]
    private static partial void LogFinished(ILogger logger, RunId runId, TestDirection direction, int steps, int largest);

    [LoggerMessage(EventId = 9156, Level = LogLevel.Warning, Message = "Run {RunId}: Find MTU reverse: {Failures} announces or acks failed to send here; the reverse result may show them as loss")]
    private static partial void LogReverseSendFailures(ILogger logger, RunId runId, long failures);

    [LoggerMessage(EventId = 9151, Level = LogLevel.Debug, Message = "Run {RunId}: Find MTU stopped after {Steps} tries; returning the partial steps")]
    private static partial void LogStopped(ILogger logger, RunId runId, int steps);
}
