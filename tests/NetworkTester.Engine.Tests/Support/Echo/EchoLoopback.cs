using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.HostMetrics;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Tests.Support.Impairment;
using NetworkTester.Engine.Tests.Support.Logging;
using NetworkTester.Engine.Timing;
using NetworkTester.Platform.Windows.Counters;
using NetworkTester.Platform.Windows.Network;
using NetworkTester.Platform.Windows.Timing;
using NetworkTester.Protocol.Probes;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Support.Echo;

/// <summary>
/// One echo session on loopback without the control channel (PRP 09): a real <see cref="UdpDataPort"/> on 127.0.0.1
/// with its <see cref="UdpEchoResponder"/>, a session armed in a real <see cref="SessionTable"/>, and optionally the PRP 22
/// <see cref="ImpairmentProxy"/> between the initiator and the data port (G19: the runner's peer port is then the
/// proxy's, and admission still binds to 127.0.0.1). Real clock, real waitable timers, fake power ports.
/// </summary>
internal sealed class EchoLoopback : IAsyncDisposable
{
    private EchoLoopback(
        CapturingLoggerProvider logs,
        IMonotonicClock clock,
        SessionTable sessions,
        UdpDataPort dataPort,
        UdpEchoResponder responder,
        FakeProcessTimingPolicy responderTiming,
        MeasurementModeScope.Factory responderMeasurementMode,
        ImpairmentProxy? proxy)
    {
        Logs = logs;
        Clock = clock;
        Sessions = sessions;
        DataPort = dataPort;
        Responder = responder;
        ResponderTiming = responderTiming;
        ResponderMeasurementMode = responderMeasurementMode;
        Proxy = proxy;
    }

    public CapturingLoggerProvider Logs { get; }

    public IMonotonicClock Clock { get; }

    public SessionTable Sessions { get; }

    public UdpDataPort DataPort { get; }

    public UdpEchoResponder Responder { get; }

    /// <summary>The responder side's power ports: the data port's threads opt out here, ServeAsync enters the mode.</summary>
    public FakeProcessTimingPolicy ResponderTiming { get; }

    public MeasurementModeScope.Factory ResponderMeasurementMode { get; }

    public ImpairmentProxy? Proxy { get; }

    public IPEndPoint DataEndPoint => DataPort.LocalEndPointV4!;

    /// <summary>Where the initiator sends: the proxy when there is one, else the data port.</summary>
    public IPEndPoint Target => Proxy?.ListenEndPoint ?? DataEndPoint;

    public static Task<EchoLoopback> StartAsync(
        ImpairmentProfile? forward = null,
        ImpairmentProfile? reverse = null,
        int seed = 9,
        bool capture = false,
        bool proxy = true)
    {
        var logs = new CapturingLoggerProvider();
        var clock = new TimeProviderMonotonicClock(TimeProvider.System);
        var options = new FixedOptionsMonitor<EngineOptions>(new EngineOptions { DataPort = 0, InterfaceAddress = "127.0.0.1" });
        var sessions = new SessionTable(TimeProvider.System, options);
        var timing = new FakeProcessTimingPolicy();
        var dataPort = new UdpDataPort(sessions, new WindowsUdpSocketOptions(), timing, clock, options, logs.CreateLogger<UdpDataPort>());
        var measurementMode = new MeasurementModeScope.Factory(timing, new FakeKeepAwake());
        var responder = new UdpEchoResponder(dataPort, clock, sessions, measurementMode, logs.CreateLogger<UdpEchoResponder>());
        dataPort.Start();
        ImpairmentProxy? impairment = null;
        if (proxy)
        {
            impairment = new ImpairmentProxy(dataPort.LocalEndPointV4!, forward ?? ImpairmentProfile.Clean, reverse ?? ImpairmentProfile.Clean, seed, capture);
        }

        return Task.FromResult(new EchoLoopback(logs, clock, sessions, dataPort, responder, timing, measurementMode, impairment));
    }

    /// <summary>A quick echo spec: small and large probes at <paramref name="ratePps"/>, a short late threshold.</summary>
    public static UdpEchoSpec Spec(TimeSpan duration, int ratePps = 50, TimeSpan? late = null) =>
        UdpEchoSpec.Default(duration) with { RatePps = ratePps, LateThreshold = late ?? TimeSpan.FromMilliseconds(500) };

    /// <summary>Arms a session for <paramref name="spec"/> from <paramref name="source"/> (127.0.0.1 by default).</summary>
    public ArmedEcho Arm(UdpEchoSpec spec, IPAddress? source = null)
    {
        var token = SessionToken.NewRandom();
        var key = RandomNumberGenerator.GetBytes(ProbeMac.KeyLength);
        var request = new ArmedSessionRequest(
            new RunId(Guid.NewGuid()), new DeviceId(Guid.Parse("22222222-2222-2222-2222-222222222222")), "HQ", ProfileKind.Latency, spec,
            source ?? IPAddress.Loopback, IsHeavy: false, TestTimes.Start.AddHours(1));
        var armed = Sessions.Create(request, token, key);
        Sessions.Arm(armed);
        return new ArmedEcho(armed, token, key);
    }

    /// <summary>
    /// The initiator's runner and the responder's serve, side by side, until the runner returns (its normal end waits the
    /// late threshold); then the responder is stopped and its report taken. <paramref name="stopAfter"/> presses Stop.
    /// </summary>
    public async Task<EchoRun> RunAsync(UdpEchoSpec spec, TimeSpan? stopAfter = null, Func<IPEndPoint, IDatagramChannel>? channel = null, ILoadContext? load = null)
    {
        var armed = Arm(spec);
        var responderSession = new TestResponderSession(armed.Session, Clock);
        using var serving = new CancellationTokenSource();
        var serve = Responder.ServeAsync(spec, responderSession, serving.Token);
        var runner = CreateRunner(channel);
        var progress = new RecordingProgress();
        using var stop = new CancellationTokenSource();
        if (stopAfter is { } after)
        {
            stop.CancelAfter(after);
        }

        var session = new TestEchoSession(armed.Token, armed.Key, Target, Clock, load);
        var output = (UdpEchoRunnerOutput)await runner.RunAsync(spec, session, progress, stop.Token).WaitAsync(TimeSpan.FromMinutes(2));
        var stoppedAt = Clock.NowNs();
        await serving.CancelAsync();
        var report = await serve.WaitAsync(TimeSpan.FromSeconds(5));
        Sessions.Disarm(armed.Token);
        return new EchoRun(output, report, progress, responderSession, armed.Session, stop.IsCancellationRequested ? stoppedAt : null);
    }

    public UdpEchoRunner CreateRunner(Func<IPEndPoint, IDatagramChannel>? channel = null)
    {
        var timing = new FakeProcessTimingPolicy();
        return new UdpEchoRunner(
            new WindowsUdpSocketOptions(),
            new WaitableTimerPreciseWaiterFactory(Clock, Logs.CreateLogger<WaitableTimerPreciseWaiterFactory>()),
            timing,
            new MeasurementModeScope.Factory(timing, new FakeKeepAwake()),
            new TestTrafficMeter(),
            new PacingCpuMeter(new ThreadCpuTime(), Clock),
            TimeProvider.System,
            Logs.CreateLogger<UdpEchoRunner>(),
            channel);
    }

    public async ValueTask DisposeAsync()
    {
        if (Proxy is not null)
        {
            await Proxy.DisposeAsync();
        }

        await DataPort.StopAsync();
    }

    internal sealed record ArmedEcho(ArmedSession Session, SessionToken Token, byte[] Key);

    internal sealed record EchoRun(
        UdpEchoRunnerOutput Output,
        ResponderReport Report,
        RecordingProgress Progress,
        TestResponderSession ResponderSession,
        ArmedSession Armed,
        long? StoppedAtNs);
}
