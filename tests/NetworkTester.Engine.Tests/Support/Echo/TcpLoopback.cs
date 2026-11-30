using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Runners.TcpConnect;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Tests.Support.Logging;
using NetworkTester.Protocol.Probes;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Support.Echo;

/// <summary>A real <see cref="TcpDataPort"/> on 127.0.0.1 with its own <see cref="SessionTable"/> (PRP 09 connect-time tests).</summary>
internal sealed class TcpLoopback : IAsyncDisposable
{
    private TcpLoopback(CapturingLoggerProvider logs, SessionTable sessions, TcpDataPort dataPort)
    {
        Logs = logs;
        Sessions = sessions;
        DataPort = dataPort;
    }

    public CapturingLoggerProvider Logs { get; }

    public SessionTable Sessions { get; }

    public TcpDataPort DataPort { get; }

    public IPEndPoint EndPoint => DataPort.LocalEndPointV4!;

    public static TcpLoopback Start()
    {
        var logs = new CapturingLoggerProvider();
        var options = new FixedOptionsMonitor<EngineOptions>(new EngineOptions { DataPort = 0, InterfaceAddress = "127.0.0.1" });
        var sessions = new SessionTable(TimeProvider.System, options);
        var port = new TcpDataPort(sessions, options, logs.CreateLogger<TcpDataPort>());
        port.Start();
        return new TcpLoopback(logs, sessions, port);
    }

    public (ArmedSession Session, SessionToken Token, byte[] Key) Arm(TestSpec spec, IPAddress? source = null)
    {
        var token = SessionToken.NewRandom();
        var key = RandomNumberGenerator.GetBytes(ProbeMac.KeyLength);
        var request = new ArmedSessionRequest(
            new RunId(Guid.NewGuid()), new DeviceId(Guid.Parse("22222222-2222-2222-2222-222222222222")), "HQ", ProfileKind.QuickCheck, spec,
            source ?? IPAddress.Loopback, IsHeavy: false, TestTimes.Start.AddHours(1));
        var armed = Sessions.Create(request, token, key);
        Sessions.Arm(armed);
        return (armed, token, key);
    }

    /// <summary>A connected client; the test owns it.</summary>
    public Socket Connect()
    {
        var client = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        client.Connect(EndPoint);
        return client;
    }

    /// <summary>How the responder answered: true when the client saw EOF or a reset within <paramref name="within"/>.</summary>
    public static bool ClosedByResponder(Socket client, TimeSpan within)
    {
        if (!client.Poll((int)within.TotalMicroseconds, SelectMode.SelectRead))
        {
            return false;
        }

        var buffer = new byte[16];
        var read = client.Receive(buffer, SocketFlags.None, out var error);
        return read == 0 || error is SocketError.ConnectionReset or SocketError.ConnectionAborted;
    }

    /// <summary>
    /// True only when <paramref name="socket"/> saw a reset (the peer's linger 0, G7) within <paramref name="within"/>; data
    /// still in flight is read and skipped until then, and a graceful FIN (read 0) is false.
    /// </summary>
    public static bool ObservedReset(Socket socket, TimeSpan within)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var buffer = new byte[64 * 1024];
        while (watch.Elapsed < within)
        {
            var left = within - watch.Elapsed;
            if (left <= TimeSpan.Zero || !socket.Poll((int)left.TotalMicroseconds, SelectMode.SelectRead))
            {
                return false;
            }

            var read = socket.Receive(buffer, SocketFlags.None, out var error);
            if (error is SocketError.ConnectionReset or SocketError.ConnectionAborted)
            {
                return true;
            }

            if (error != SocketError.Success || read == 0)
            {
                return false;
            }
        }

        return false;
    }

    public ValueTask DisposeAsync() => DataPort.StopAsync();
}
