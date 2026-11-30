using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetworkTester.Domain;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Statistics;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Runners.UdpEcho;

/// <summary>
/// The shared UDP data port (protocol.md P-1, P-12): one socket per address family on <c>EngineOptions.DataPort</c>
/// (IPv4 always; IPv6 too when no interface is chosen), DF set, Winsock resets off, a dedicated receive thread per
/// socket ("nt-data-udp4"/"nt-data-udp6", Highest). Each datagram runs the P-12.2 pipeline cheapest check first —
/// length, header, size for its type, armed token, source IP, type for the session's kind, probe MAC — then P-12.3 port learning / NAT rebind,
/// then its type's <see cref="IUdpProbeHandler"/>. Every drop is silent: nothing is answered for an unarmed source.
/// </summary>
public sealed partial class UdpDataPort : IAsyncDisposable
{
    internal const int ReceiveBufferBytes = 65_536;
    private const int PollMicroseconds = 50_000;
    private const long TickEveryNs = 10_000_000;
    private static readonly TimeSpan s_joinBudget = TimeSpan.FromMilliseconds(500);

    private readonly SessionTable _sessions;
    private readonly IUdpSocketOptions _socketOptions;
    private readonly IProcessTimingPolicy _timing;
    private readonly IMonotonicClock _clock;
    private readonly IOptionsMonitor<EngineOptions> _options;
    private readonly ILogger<UdpDataPort> _logger;
    private readonly IUdpProbeHandler?[] _handlers = new IUdpProbeHandler?[byte.MaxValue + 1];
    private readonly Lock _lock = new();
    private Endpoint? _v4;
    private Endpoint? _v6;
    private long _short;
    private long _badHeader;
    private long _badSize;
    private long _unarmed;
    private long _wrongAddress;
    private long _wrongPort;
    private long _noHandler;
    private long _wrongType;
    private long _receiveErrors;
    private long _sessionEnded;
    private long _replyFailures;

    public UdpDataPort(
        SessionTable sessions,
        IUdpSocketOptions socketOptions,
        IProcessTimingPolicy timing,
        IMonotonicClock clock,
        IOptionsMonitor<EngineOptions> options,
        ILogger<UdpDataPort> logger)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(socketOptions);
        ArgumentNullException.ThrowIfNull(timing);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);
        _sessions = sessions;
        _socketOptions = socketOptions;
        _timing = timing;
        _clock = clock;
        _options = options;
        _logger = logger;
    }

    public IPEndPoint? LocalEndPointV4 => Volatile.Read(ref _v4)?.LocalEndPoint;

    public IPEndPoint? LocalEndPointV6 => Volatile.Read(ref _v6)?.LocalEndPoint;

    /// <summary>Datagrams dropped before a session was found, by reason (tests and diagnostics).</summary>
    internal long DroppedShort => Interlocked.Read(ref _short);

    internal long DroppedBadHeader => Interlocked.Read(ref _badHeader);

    internal long DroppedBadSize => Interlocked.Read(ref _badSize);

    internal long DroppedUnarmed => Interlocked.Read(ref _unarmed);

    internal long DroppedWrongAddress => Interlocked.Read(ref _wrongAddress);

    internal long DroppedWrongPort => Interlocked.Read(ref _wrongPort);

    internal long DroppedNoHandler => Interlocked.Read(ref _noHandler);

    /// <summary>Probes whose type does not belong to their session's test kind (PRP 11).</summary>
    internal long DroppedWrongType => Interlocked.Read(ref _wrongType);

    internal long ReplyFailures => Interlocked.Read(ref _replyFailures);

    /// <summary>Admitted datagrams whose session ended (its MACs disposed) while the receive thread was on them.</summary>
    internal long DroppedSessionEnded => Interlocked.Read(ref _sessionEnded);

    /// <summary>Receive errors other than an oversized datagram (the first one is logged).</summary>
    internal long ReceiveErrors => Interlocked.Read(ref _receiveErrors);

    internal Socket? SocketV4 => Volatile.Read(ref _v4)?.Socket;

    internal Socket? SocketV6 => Volatile.Read(ref _v6)?.Socket;

    /// <summary>
    /// Binds on the configured interface (or every interface) and data port. A bind failure of the primary family throws
    /// the <see cref="SocketException"/> (the host words it as for the control port); an extra IPv6 socket that cannot
    /// bind is logged and skipped.
    /// </summary>
    public void Start()
    {
        lock (_lock)
        {
            if (_v4 is not null || _v6 is not null)
            {
                return;
            }

            var options = _options.CurrentValue;
            var port = options.DataPort;
            var chosen = options.InterfaceAddress is { } text && IPAddress.TryParse(text, out var parsed) ? parsed : null;
            if (chosen is null)
            {
                Volatile.Write(ref _v4, Open(new IPEndPoint(IPAddress.Any, port), tick: true));
                if (Socket.OSSupportsIPv6)
                {
                    try
                    {
                        Volatile.Write(ref _v6, Open(new IPEndPoint(IPAddress.IPv6Any, port), tick: false));
                    }
                    catch (SocketException ex)
                    {
                        LogNoIPv6(_logger, port, ex.SocketErrorCode);
                    }
                }
            }
            else if (chosen.AddressFamily == AddressFamily.InterNetworkV6)
            {
                Volatile.Write(ref _v6, Open(new IPEndPoint(chosen, port), tick: true));
            }
            else
            {
                Volatile.Write(ref _v4, Open(new IPEndPoint(chosen, port), tick: true));
            }

            LogStarted(_logger, port);
        }
    }

    /// <summary>Closes the sockets; the receive threads notice within one 50 ms poll.</summary>
    public ValueTask StopAsync()
    {
        Endpoint?[] endpoints;
        lock (_lock)
        {
            endpoints = [Interlocked.Exchange(ref _v4, null), Interlocked.Exchange(ref _v6, null)];
        }

        foreach (var endpoint in endpoints.OfType<Endpoint>())
        {
            endpoint.Stop(s_joinBudget);
        }

        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync() => StopAsync();

    /// <summary>The handler for one probe type (Echo: PRP 09, Mtu/MtuAck: PRP 11); a later one replaces it.</summary>
    internal void RegisterHandler(IUdpProbeHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        Volatile.Write(ref _handlers[(byte)handler.Type], handler);
    }

    /// <summary>
    /// A reply from the data port (DF already set on the socket) to an admitted source. Allocation-free; a send error
    /// (WSAEMSGSIZE included, G7) is counted, never thrown at the receive thread.
    /// </summary>
    internal void SendReply(ReadOnlySpan<byte> datagram, SocketAddress toAddress)
    {
        if (SendProbe(datagram, toAddress) != SocketError.Success)
        {
            Interlocked.Increment(ref _replyFailures);
        }
    }

    /// <summary>
    /// One datagram from the data port (DF set, P-8.3) to <paramref name="toAddress"/>: the responder's reverse MTU probes
    /// (PRP 11) need the error itself, because <see cref="SocketError.MessageSize"/> is this device's PMTU cache refusing
    /// the size (G1), never loss. Never throws for a socket error; <see cref="SocketError.NotSocket"/> = port closed.
    /// </summary>
    internal SocketError SendProbe(ReadOnlySpan<byte> datagram, SocketAddress toAddress)
    {
        ArgumentNullException.ThrowIfNull(toAddress);
        var endpoint = toAddress.Family == AddressFamily.InterNetworkV6 ? Volatile.Read(ref _v6) : Volatile.Read(ref _v4);
        if (endpoint is null)
        {
            return SocketError.NotSocket;
        }

        try
        {
            endpoint.Socket.SendTo(datagram, SocketFlags.None, toAddress);
            return SocketError.Success;
        }
        catch (SocketException ex)
        {
            return ex.SocketErrorCode;
        }
        catch (ObjectDisposedException)
        {
            return SocketError.NotSocket;
        }
    }

    private Endpoint Open(IPEndPoint bindTo, bool tick)
    {
        var socket = new Socket(bindTo.AddressFamily, SocketType.Dgram, ProtocolType.Udp)
        {
            ExclusiveAddressUse = true,
            ReceiveBufferSize = NetworkTesterDefaults.EchoReceiveBufferBytes,
            SendBufferSize = NetworkTesterDefaults.EchoReceiveBufferBytes,
        };
        try
        {
            if (bindTo.AddressFamily == AddressFamily.InterNetworkV6)
            {
                socket.DualMode = false;
            }

            socket.Bind(bindTo);
            _socketOptions.DisableConnReset(socket);
            _socketOptions.SetDontFragment(socket, true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }

        var endpoint = new Endpoint(socket, (IPEndPoint)socket.LocalEndPoint!);
        var thread = new Thread(() => ReceiveLoop(endpoint, tick))
        {
            IsBackground = true,
            Priority = ThreadPriority.Highest,
            Name = bindTo.AddressFamily == AddressFamily.InterNetworkV6 ? "nt-data-udp6" : "nt-data-udp4",
        };
        endpoint.Thread = thread;
        thread.Start();
        return endpoint;
    }

    /// <summary>
    /// The receive thread (opted out of power throttling, G12): one pre-allocated buffer and source address; no
    /// allocation per datagram.
    /// </summary>
    private void ReceiveLoop(Endpoint endpoint, bool tick)
    {
        _timing.OptOutCurrentThread();
        var socket = endpoint.Socket;
        var buffer = GC.AllocateUninitializedArray<byte>(ReceiveBufferBytes, pinned: true);
        var fromAddress = new SocketAddress(socket.AddressFamily);
        var lastTickNs = _clock.NowNs() - TickEveryNs;
        while (!endpoint.Stopping)
        {
            bool readable;
            try
            {
                readable = socket.Poll(PollMicroseconds, SelectMode.SelectRead);
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (SocketException ex)
            {
                OnPollFailed(endpoint, ex.SocketErrorCode);
                return;
            }

            if (readable)
            {
                int length;
                try
                {
                    length = socket.ReceiveFrom(buffer, SocketFlags.None, fromAddress);
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
                catch (SocketException) when (endpoint.Stopping)
                {
                    return;
                }
                catch (SocketException ex) when (ex.SocketErrorCode == SocketError.MessageSize)
                {
                    // G5: larger than any probe; dropped and counted, never fatal to the thread.
                    Interlocked.Increment(ref _badSize);
                    continue;
                }
                catch (SocketException ex)
                {
                    CountReceiveError(endpoint, ex.SocketErrorCode);
                    continue;
                }

                var receiveNs = _clock.NowNs();
                try
                {
                    Admit(buffer.AsSpan(0, length), socket.AddressFamily, fromAddress, receiveNs);
                }
                catch (ObjectDisposedException)
                {
                    // The session ended under this datagram (ResponderSessionHost.Finish disposes its MACs after the
                    // disarm): the probe is dropped, the thread lives on for every other session.
                    Interlocked.Increment(ref _sessionEnded);
                }
            }

            if (tick)
            {
                var now = _clock.NowNs();
                if (now - lastTickNs >= TickEveryNs)
                {
                    lastTickNs = now;
                    Tick(now);
                }
            }
        }
    }

    /// <summary>Once per thread, outside the per-packet path: the thread ends; said aloud unless the port is stopping.</summary>
    private void OnPollFailed(Endpoint endpoint, SocketError error)
    {
        if (!endpoint.Stopping)
        {
            LogReceiveThreadEnded(_logger, endpoint.LocalEndPoint.Port, error);
        }
    }

    /// <summary>Counted every time; only the first is logged, so a stream of failures never floods the log.</summary>
    private void CountReceiveError(Endpoint endpoint, SocketError error)
    {
        if (Interlocked.Increment(ref _receiveErrors) == 1)
        {
            LogFirstReceiveError(_logger, endpoint.LocalEndPoint.Port, error);
        }
    }

    /// <summary>P-12.2 in order, cheapest first, then P-12.3; every drop is silent.</summary>
    private void Admit(Span<byte> datagram, AddressFamily family, SocketAddress from, long receiveNs)
    {
        if (datagram.Length < ProbeLimits.HeaderBytes)
        {
            Interlocked.Increment(ref _short);
            return;
        }

        if (!ProbeCodec.TryRead(datagram, out var header))
        {
            Interlocked.Increment(ref _badHeader);
            return;
        }

        if (!ProbeLimits.IsValidLength(header.Type, family, datagram.Length))
        {
            Interlocked.Increment(ref _badSize);
            return;
        }

        if (!_sessions.TryGetArmed(header.Token, out var session))
        {
            Interlocked.Increment(ref _unarmed);
            return;
        }

        if (!SocketAddressBytes.SameAddress(from, session.SourceAddressBytes.Span))
        {
            Interlocked.Increment(ref _wrongAddress);
            return;
        }

        // PRP 11: a probe type only reaches a session of its own test kind (Echo on an MTU session, Mtu on an echo one: drop).
        if (!AcceptsType(session.Kind, header.Type))
        {
            Interlocked.Increment(ref _wrongType);
            return;
        }

        // An MtuAck carries an echo MAC (P-8.5); either MAC is checked before the port is learned or rebound (P-12.3).
        var isAck = header.Type == ProbeType.MtuAck;
        if (!(isAck ? session.Mac.VerifyEchoMac(datagram) : session.Mac.VerifyProbeMac(datagram)))
        {
            session.Counters.CountBadMac();
            return;
        }

        if (!(isAck ? AdmitAckPort(session, from) : AdmitPort(session, from, header.Seq)))
        {
            Interlocked.Increment(ref _wrongPort);
            return;
        }

        if (Volatile.Read(ref _handlers[(byte)header.Type]) is not { } handler)
        {
            Interlocked.Increment(ref _noHandler);
            return;
        }

        handler.OnProbe(datagram, header, session, from, receiveNs);
    }

    /// <summary>
    /// P-12.3: the first valid packet teaches the port; a later one from another port is a NAT rebind only when its seq
    /// is above the highest seen (then <see cref="ArmedSession.LearnPort"/> counts it); otherwise it is a replay.
    /// </summary>
    private static bool AdmitPort(ArmedSession session, SocketAddress from, uint seq)
    {
        var learned = session.LearnedPort;
        if (learned == 0)
        {
            session.LearnPort(from);
            session.HighestSeq = seq;
            return true;
        }

        var after = SequenceArithmetic.IsGreater(seq, session.HighestSeq);
        if (!SocketAddressBytes.SamePort(from, learned))
        {
            if (!after)
            {
                return false;
            }

            session.LearnPort(from);
        }

        if (after)
        {
            session.HighestSeq = seq;
        }

        return true;
    }

    /// <summary>
    /// An MtuAck answers this responder's own reverse probe and carries this side's seq, not the initiator's: it is
    /// admitted only from the port already learned and never teaches, rebinds or advances <see cref="ArmedSession.HighestSeq"/>.
    /// </summary>
    private static bool AdmitAckPort(ArmedSession session, SocketAddress from) =>
        session.LearnedPort is var learned and not 0 && SocketAddressBytes.SamePort(from, learned);

    private static bool AcceptsType(TestKind kind, ProbeType type) => type switch
    {
        ProbeType.Echo => kind == TestKind.UdpEcho,
        ProbeType.Mtu or ProbeType.MtuAck => kind == TestKind.PathMtu,
        _ => false,
    };

    private void Tick(long nowNs)
    {
        foreach (var handler in _handlers)
        {
            handler?.OnTick(nowNs);
        }
    }

    [LoggerMessage(EventId = 9101, Level = LogLevel.Information, Message = "UDP data port {Port} open")]
    private static partial void LogStarted(ILogger logger, int port);

    [LoggerMessage(EventId = 9102, Level = LogLevel.Information, Message = "UDP data port {Port}: no IPv6 socket ({Error}); IPv4 only")]
    private static partial void LogNoIPv6(ILogger logger, int port, SocketError error);

    [LoggerMessage(EventId = 9103, Level = LogLevel.Error, Message = "UDP data port {Port}: the receive thread ended ({Error}); this port no longer answers until the engine restarts")]
    private static partial void LogReceiveThreadEnded(ILogger logger, int port, SocketError error);

    [LoggerMessage(EventId = 9104, Level = LogLevel.Warning, Message = "UDP data port {Port}: a receive failed ({Error}); counted and continuing (later ones are counted only)")]
    private static partial void LogFirstReceiveError(ILogger logger, int port, SocketError error);

    /// <summary>One bound socket and its receive thread.</summary>
    private sealed class Endpoint(Socket socket, IPEndPoint localEndPoint)
    {
        private volatile bool _stopping;

        public Socket Socket { get; } = socket;

        public IPEndPoint LocalEndPoint { get; } = localEndPoint;

        public Thread? Thread { get; set; }

        public bool Stopping => _stopping;

        public void Stop(TimeSpan joinBudget)
        {
            _stopping = true;
            Socket.Dispose();
            if (Thread is { } thread && thread != System.Threading.Thread.CurrentThread)
            {
                thread.Join(joinBudget);
            }
        }
    }
}
