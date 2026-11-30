using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Runners.PathMtu;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Tests.Support.Echo;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Tests.Support.Impairment;
using NetworkTester.Engine.Tests.Support.Logging;
using NetworkTester.Engine.Timing;
using NetworkTester.Platform.Windows.Network;
using NetworkTester.Platform.Windows.Timing;
using NetworkTester.Protocol.Probes;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Support.PathMtu;

/// <summary>
/// One Find MTU session on loopback without the control channel (PRP 11), as <see cref="EchoLoopback"/> is for echo: a
/// real <see cref="UdpDataPort"/> on 127.0.0.1 with its <see cref="PathMtuResponder"/>, a session armed in a real
/// <see cref="SessionTable"/>, and optionally the PRP 22 <see cref="ImpairmentProxy"/> in between. Loopback carries every
/// size (G8), so the size limits come from the proxy's caps only. Real clock, real waitable timers.
/// </summary>
internal sealed class MtuLoopback : IAsyncDisposable
{
    /// <summary>Short tries keep the tests quick; the rule (max(300 ms, 3 × RTT)) is the coordinator's, tested apart.</summary>
    public static readonly TimeSpan PerTry = TimeSpan.FromMilliseconds(150);

    private MtuLoopback(CapturingLoggerProvider logs, IMonotonicClock clock, SessionTable sessions, UdpDataPort dataPort, PathMtuResponder responder, ImpairmentProxy? proxy)
    {
        Logs = logs;
        Clock = clock;
        Sessions = sessions;
        DataPort = dataPort;
        Responder = responder;
        Proxy = proxy;
    }

    public CapturingLoggerProvider Logs { get; }

    public IMonotonicClock Clock { get; }

    public SessionTable Sessions { get; }

    public UdpDataPort DataPort { get; }

    public PathMtuResponder Responder { get; }

    public ImpairmentProxy? Proxy { get; }

    public IPEndPoint DataEndPoint => DataPort.LocalEndPointV4!;

    /// <summary>Where the initiator sends: the proxy when there is one, else the data port.</summary>
    public IPEndPoint Target => Proxy?.ListenEndPoint ?? DataEndPoint;

    public static MtuLoopback Start(ImpairmentProfile? forward = null, ImpairmentProfile? reverse = null, bool proxy = true)
    {
        var logs = new CapturingLoggerProvider();
        var clock = new TimeProviderMonotonicClock(TimeProvider.System);
        var options = new FixedOptionsMonitor<EngineOptions>(new EngineOptions { DataPort = 0, InterfaceAddress = "127.0.0.1" });
        var sessions = new SessionTable(TimeProvider.System, options);
        var dataPort = new UdpDataPort(sessions, new WindowsUdpSocketOptions(), new FakeProcessTimingPolicy(), clock, options, logs.CreateLogger<UdpDataPort>());
        var responder = new PathMtuResponder(dataPort, Waiters(clock, logs), clock, sessions, logs.CreateLogger<PathMtuResponder>());
        dataPort.Start();
        var impairment = proxy
            ? new ImpairmentProxy(dataPort.LocalEndPointV4!, forward ?? ImpairmentProfile.Clean, reverse ?? ImpairmentProfile.Clean, seed: 11)
            : null;
        return new MtuLoopback(logs, clock, sessions, dataPort, responder, impairment);
    }

    /// <summary>The planner's IPv4 search with <see cref="PerTry"/> tries.</summary>
    public static PathMtuSpec Spec(TestDirection direction) =>
        PathMtuSpec.Default(direction, IpVersion.IPv4, idleRtt: null) with { PerTryTimeout = PerTry };

    /// <summary>Datagrams above <paramref name="payloadBytes"/> vanish silently (a tunnel blackhole).</summary>
    public static ImpairmentProfile Cap(int payloadBytes, bool passNoDf = false) => new() { SizeCapBytes = payloadBytes, PassNoDf = passNoDf };

    public ArmedMtu Arm(PathMtuSpec spec)
    {
        var token = SessionToken.NewRandom();
        var key = RandomNumberGenerator.GetBytes(ProbeMac.KeyLength);
        var request = new ArmedSessionRequest(
            new RunId(Guid.NewGuid()), new DeviceId(Guid.Parse("22222222-2222-2222-2222-222222222222")), "HQ", ProfileKind.CommissionLink, spec,
            IPAddress.Loopback, IsHeavy: false, TestTimes.Start.AddHours(1));
        var armed = Sessions.Create(request, token, key);
        Sessions.Arm(armed);
        return new ArmedMtu(armed, token, key);
    }

    /// <summary>The runner and the responder side by side; both end on their own (the responder once the other side is quiet).</summary>
    public async Task<MtuRun> RunAsync(PathMtuSpec spec, Func<IPEndPoint, IDatagramChannel>? channel = null)
    {
        var armed = Arm(spec);
        var responderSession = new TestResponderSession(armed.Session, Clock);
        var serve = Responder.ServeAsync(spec, responderSession, CancellationToken.None);
        var progress = new RecordingProgress();
        var session = new TestEchoSession(armed.Token, armed.Key, Target, Clock);
        var output = (PathMtuRunnerOutput)await CreateRunner(channel).RunAsync(spec, session, progress, CancellationToken.None).WaitAsync(TimeSpan.FromMinutes(1));
        var report = await serve.WaitAsync(TimeSpan.FromSeconds(30));
        Sessions.Disarm(armed.Token);
        return new MtuRun(output, report, progress, responderSession);
    }

    public PathMtuRunner CreateRunner(Func<IPEndPoint, IDatagramChannel>? channel = null) =>
        new(new WindowsUdpSocketOptions(), Waiters(Clock, Logs), TimeProvider.System, Logs.CreateLogger<PathMtuRunner>(), channel);

    public async ValueTask DisposeAsync()
    {
        if (Proxy is not null)
        {
            await Proxy.DisposeAsync();
        }

        await DataPort.StopAsync();
    }

    private static WaitableTimerPreciseWaiterFactory Waiters(IMonotonicClock clock, CapturingLoggerProvider logs) =>
        new(clock, logs.CreateLogger<WaitableTimerPreciseWaiterFactory>());

    internal sealed record ArmedMtu(ArmedSession Session, SessionToken Token, byte[] Key);

    internal sealed record MtuRun(PathMtuRunnerOutput Output, ResponderReport Report, RecordingProgress Progress, TestResponderSession ResponderSession)
    {
        /// <summary>This direction's half of the summary, as the coordinator computes it.</summary>
        public Domain.Mtu.MtuSummary Summary => Output.ApplyTo(RunSummary.Empty, Report).Mtu!;
    }
}
