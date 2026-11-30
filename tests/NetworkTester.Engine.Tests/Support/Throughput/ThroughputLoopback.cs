using Microsoft.Extensions.Logging;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.HostMetrics;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Runners.TcpThroughput;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Tests.Support.Echo;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Timing;
using NetworkTester.Platform.Windows.Counters;
using NetworkTester.Platform.Windows.Network;
using NetworkTester.Platform.Windows.Timing;

namespace NetworkTester.Engine.Tests.Support.Throughput;

/// <summary>
/// One throughput direction on loopback without the control channel (PRP 10): PRP 09's <see cref="TcpLoopback"/> (a real
/// data port and session table) with a real <see cref="TcpThroughputResponder"/>, and a real runner whose peer Progress
/// is relayed from that responder. Real clock, real waitable timers and SIO_TCP_INFO, fake power ports.
/// </summary>
internal sealed class ThroughputLoopback : IAsyncDisposable
{
    private ThroughputLoopback(TcpLoopback tcp, IMonotonicClock clock, TcpThroughputResponder responder)
    {
        Tcp = tcp;
        Clock = clock;
        Responder = responder;
    }

    public TcpLoopback Tcp { get; }

    public IMonotonicClock Clock { get; }

    public TcpThroughputResponder Responder { get; }

    public static ThroughputLoopback Start()
    {
        var tcp = TcpLoopback.Start();
        var clock = new TimeProviderMonotonicClock(TimeProvider.System);
        var responder = new TcpThroughputResponder(
            tcp.DataPort, new WindowsTcpInfoReader(), new FakeTcpSettingsInfo(), Waiters(tcp, clock), new TestTrafficMeter(), new PacingCpuMeter(new ThreadCpuTime(), clock), tcp.Logs.CreateLogger<TcpThroughputResponder>());
        return new ThroughputLoopback(tcp, clock, responder);
    }

    public static TcpThroughputSpec Spec(
        TestDirection direction, int rateMbps = 10, double seconds = 5, double omitSeconds = 2, int streams = 4, int? windowOverrideBytes = null) =>
        new(direction, rateMbps, TimeSpan.FromSeconds(seconds), TimeSpan.FromSeconds(omitSeconds), streams, 128 * 1024, windowOverrideBytes);

    public TcpThroughputRunner CreateRunner(ITcpInfoReader? reader = null, IStreamSocketSetup? setup = null)
    {
        var timing = new FakeProcessTimingPolicy();
        return new TcpThroughputRunner(
            reader ?? new WindowsTcpInfoReader(),
            new FakeTcpSettingsInfo(),
            Waiters(Tcp, Clock),
            new MeasurementModeScope.Factory(timing, new FakeKeepAwake()),
            new TestTrafficMeter(),
            new PacingCpuMeter(new ThreadCpuTime(), Clock),
            TimeProvider.System,
            Tcp.Logs.CreateLogger<TcpThroughputRunner>(),
            setup ?? new SocketStreamSetup());
    }

    /// <summary>
    /// The responder's serve and the runner side by side until the runner returns; the responder ends when the runner's
    /// resets reach it. <paramref name="stopAfter"/> presses Stop on both at once.
    /// </summary>
    public async Task<ThroughputRun> RunAsync(TcpThroughputSpec spec, TimeSpan? stopAfter = null, TcpThroughputRunner? runner = null, ILoadContext? load = null)
    {
        var (armed, token, key) = Tcp.Arm(spec);
        var relay = new RelayTestSession(token, key, Tcp.EndPoint, Clock, load);
        using var stop = new CancellationTokenSource();
        var serve = Responder.ServeAsync(spec, relay.ResponderSide(armed), stop.Token);
        if (stopAfter is { } after)
        {
            stop.CancelAfter(after);
        }

        var progress = new RecordingProgress();
        var output = (TcpThroughputRunnerOutput)await (runner ?? CreateRunner()).RunAsync(spec, relay, progress, stop.Token).WaitAsync(TimeSpan.FromMinutes(1));
        var runnerEndedNs = Clock.NowNs();
        var report = await serve.WaitAsync(TimeSpan.FromSeconds(15));
        var responderEndedNs = Clock.NowNs();
        Tcp.Sessions.Disarm(token);
        var seconds = progress.Samples.OfType<RunSample.ThroughputSecond>().Select(s => s.Interval).ToList();
        return new ThroughputRun(output.WithRunFacts(null, report), report, seconds, relay, runnerEndedNs, responderEndedNs);
    }

    public ValueTask DisposeAsync() => Tcp.DisposeAsync();

    private static WaitableTimerPreciseWaiterFactory Waiters(TcpLoopback tcp, IMonotonicClock clock) =>
        new(clock, tcp.Logs.CreateLogger<WaitableTimerPreciseWaiterFactory>());
}
