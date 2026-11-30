using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Runners.TcpConnect;

/// <summary>
/// The shared TCP data listener (protocol.md P-1, P-12.4) on <c>EngineOptions.DataPort</c>, reused by PRP 10. The kernel
/// completes a handshake before the app sees it (PRP 09 G14), so admission is after accept: a source address with no
/// armed session is reset at once (linger 0), with nothing read or sent. An armed source then has 2 s to send a valid
/// 32-byte stream hello (purpose 2/3 → the registered stream sink, PRP 10); a connect-time attempt sends nothing and is
/// counted when the initiator resets it (the responder never closes first, G15); anything else, or nothing within 2 s
/// (the backstop), is reset. A valid throughput hello may beat the responder's own <c>Start</c> (the initiator connects as
/// soon as it has sent <c>Start</c>): it waits up to 2 s more for the session's sink (PRP 10).
/// Each listener accepts on a thread of its own ("nt-data-tcp4"/"nt-data-tcp6"), never the
/// thread pool: a busy pool completes an accept only after the initiator's immediate reset, and the attempt is then lost
/// (<c>ConnectionReset</c> at accept, no source to count it against; PRP 09 Deviation 37).
/// </summary>
public sealed partial class TcpDataPort : IAsyncDisposable
{
    private const int Backlog = 64;
    private static readonly TimeSpan s_helloWindow = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan s_stopBudget = TimeSpan.FromSeconds(1);

    private readonly SessionTable _sessions;
    private readonly IOptionsMonitor<EngineOptions> _options;
    private readonly ILogger<TcpDataPort> _logger;
    private readonly ConcurrentDictionary<SessionToken, TcpConnectTally> _tallies = new();
    private readonly ConcurrentDictionary<SessionToken, TaskCompletionSource<ITcpStreamSink>> _streams = new();
    private readonly ConcurrentDictionary<Task, byte> _handlers = new();
    private readonly Lock _lock = new();
    private readonly Lock _helloMac = new();
    private Listener[] _listeners = [];
    private CancellationTokenSource? _stopping;
    private long _refused;
    private long _backstops;
    private long _badHellos;

    public TcpDataPort(SessionTable sessions, IOptionsMonitor<EngineOptions> options, ILogger<TcpDataPort> logger)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);
        _sessions = sessions;
        _options = options;
        _logger = logger;
    }

    public IPEndPoint? LocalEndPointV4 => Array.Find(Volatile.Read(ref _listeners), l => l.EndPoint.AddressFamily == AddressFamily.InterNetwork)?.EndPoint;

    /// <summary>Unarmed sources reset at accept (tests and diagnostics).</summary>
    internal long Refused => Interlocked.Read(ref _refused);

    /// <summary>Armed sources that sent nothing and did not close within 2 s.</summary>
    internal long Backstops => Interlocked.Read(ref _backstops);

    /// <summary>Bytes that were not a valid hello for an armed session and a registered sink.</summary>
    internal long BadHellos => Interlocked.Read(ref _badHellos);

    /// <summary>Binds like the UDP data port (IPv4 always; IPv6 too when no interface is chosen); the primary bind may throw.</summary>
    public void Start()
    {
        lock (_lock)
        {
            if (_listeners.Length > 0)
            {
                return;
            }

            var options = _options.CurrentValue;
            var port = options.DataPort;
            var chosen = options.InterfaceAddress is { } text && IPAddress.TryParse(text, out var parsed) ? parsed : null;
            var stopping = new CancellationTokenSource();
            var listeners = new List<Listener>();
            try
            {
                listeners.Add(Open(new IPEndPoint(chosen ?? IPAddress.Any, port)));
                if (chosen is null && Socket.OSSupportsIPv6)
                {
                    try
                    {
                        listeners.Add(Open(new IPEndPoint(IPAddress.IPv6Any, port)));
                    }
                    catch (SocketException ex)
                    {
                        LogNoIPv6(_logger, port, ex.SocketErrorCode);
                    }
                }
            }
            catch
            {
                foreach (var listener in listeners)
                {
                    listener.Socket.Dispose();
                }

                stopping.Dispose();
                throw;
            }

            _stopping = stopping;
            foreach (var listener in listeners)
            {
                var name = listener.EndPoint.AddressFamily == AddressFamily.InterNetworkV6 ? "nt-data-tcp6" : "nt-data-tcp4";
                listener.Loop = DedicatedThread.Run(name, () => AcceptLoop(listener.Socket, stopping.Token));
            }

            Volatile.Write(ref _listeners, [.. listeners]);
            LogStarted(_logger, port);
        }
    }

    public async ValueTask StopAsync()
    {
        Listener[] listeners;
        CancellationTokenSource? stopping;
        lock (_lock)
        {
            listeners = _listeners;
            stopping = _stopping;
            _listeners = [];
            _stopping = null;
        }

        if (stopping is null)
        {
            return;
        }

        await stopping.CancelAsync().ConfigureAwait(false);
        foreach (var listener in listeners)
        {
            listener.Socket.Dispose();
        }

        var pending = listeners.Select(l => l.Loop).OfType<Task>().Concat(_handlers.Keys).ToArray();
        try
        {
            await Task.WhenAll(pending).WaitAsync(s_stopBudget).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            LogStopSlow(_logger, pending.Count(t => !t.IsCompleted));
        }

        stopping.Dispose();
    }

    public ValueTask DisposeAsync() => StopAsync();

    /// <summary>The attempts of <paramref name="session"/> (a connect-time session), created on first use.</summary>
    internal TcpConnectTally TallyFor(ArmedSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return _tallies.GetOrAdd(session.Token, _ => new TcpConnectTally());
    }

    /// <summary>
    /// PRP 10: sockets whose hello names this token (purpose 2 or 3) go to <paramref name="sink"/>, including those that
    /// arrived first and are waiting for it.
    /// </summary>
    internal void RegisterStreamTarget(SessionToken token, ITcpStreamSink sink)
    {
        ArgumentNullException.ThrowIfNull(sink);
        _streams.AddOrUpdate(
            token,
            _ => Completed(sink),
            (_, existing) => existing.TrySetResult(sink) ? existing : Completed(sink));
    }

    internal void Unregister(SessionToken token)
    {
        _tallies.TryRemove(token, out _);
        if (_streams.TryRemove(token, out var sink))
        {
            sink.TrySetCanceled();
        }
    }

    private static TaskCompletionSource<ITcpStreamSink> Completed(ITcpStreamSink sink)
    {
        var source = NewSinkSource();
        source.SetResult(sink);
        return source;
    }

    private static TaskCompletionSource<ITcpStreamSink> NewSinkSource() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static void Reset(Socket socket)
    {
        try
        {
            socket.LingerState = new LingerOption(true, 0);
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
        {
            // Already gone: nothing to reset.
        }

        socket.Dispose();
    }

    private static Listener Open(IPEndPoint bindTo)
    {
        var socket = new Socket(bindTo.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { ExclusiveAddressUse = true };
        try
        {
            if (bindTo.AddressFamily == AddressFamily.InterNetworkV6)
            {
                socket.DualMode = false;
            }

            socket.Bind(bindTo);
            socket.Listen(Backlog);
            return new Listener(socket, (IPEndPoint)socket.LocalEndPoint!);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>
    /// A blocking accept, always waiting when the next handshake completes (StopAsync cancels, then closes the listener,
    /// which ends it). The admission part of <see cref="HandleAsync"/> runs here synchronously, up to its first await.
    /// </summary>
    private void AcceptLoop(Socket listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            Socket client;
            try
            {
                client = listener.Accept();
            }
            catch (Exception ex) when (ex is ObjectDisposedException || (ex is SocketException && ct.IsCancellationRequested))
            {
                return;
            }
            catch (SocketException ex)
            {
                // A connection reset before accept completed it: nothing to admit.
                LogAcceptFailed(_logger, ex.SocketErrorCode);
                continue;
            }

            var handler = HandleAsync(client, ct);
            _handlers.TryAdd(handler, 0);
            _ = handler.ContinueWith(t => _handlers.TryRemove(t, out _), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }

    private async Task HandleAsync(Socket client, CancellationToken ct)
    {
        try
        {
            var source = (client.RemoteEndPoint as IPEndPoint)?.Address;
            if (source is null || !_sessions.HasArmedSessionFrom(source))
            {
                Interlocked.Increment(ref _refused);
                Reset(client);
                return;
            }

            TcpConnectTally? tally = null;
            if (_sessions.TryGetArmedFrom(source, TestKind.TcpConnect, out var connect))
            {
                tally = TallyFor(connect);
                tally.OnAttemptAccepted();
                _sessions.NotifyTcpAdmitted(connect);
            }

            var hello = new byte[StreamHello.Length];
            var read = await ReadHelloAsync(client, hello, ct).ConfigureAwait(false);
            if (read is null)
            {
                Interlocked.Increment(ref _backstops);
                Reset(client);
                return;
            }

            if (read == 0)
            {
                // The initiator's RST (or FIN) with no bytes: a finished connect-time attempt.
                tally?.OnAttemptClosedByPeer();
                Reset(client);
                return;
            }

            if (read == StreamHello.Length && await TryHandOverAsync(client, hello, source, ct).ConfigureAwait(false))
            {
                return;
            }

            Interlocked.Increment(ref _badHellos);
            Reset(client);
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException or OperationCanceledException)
        {
            Reset(client);
        }
    }

    /// <summary>Bytes read (0 = closed or reset with none), or null when the 2 s window passed with neither.</summary>
    private static async Task<int?> ReadHelloAsync(Socket client, byte[] hello, CancellationToken ct)
    {
        using var window = CancellationTokenSource.CreateLinkedTokenSource(ct);
        window.CancelAfter(s_helloWindow);
        var read = 0;
        try
        {
            while (read < hello.Length)
            {
                var n = await client.ReceiveAsync(hello.AsMemory(read), SocketFlags.None, window.Token).ConfigureAwait(false);
                if (n == 0)
                {
                    break;
                }

                read += n;
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return read == 0 ? null : read;
        }
        catch (SocketException ex) when (ex.SocketErrorCode is SocketError.ConnectionReset or SocketError.ConnectionAborted)
        {
            return read;
        }

        return read;
    }

    private async Task<bool> TryHandOverAsync(Socket client, byte[] hello, IPAddress source, CancellationToken ct)
    {
        if (!StreamHello.TryParse(hello, out var token, out var index, out var purpose)
            || purpose == StreamHello.PurposeConnect
            || !_sessions.TryGetArmed(token, out var session)
            || session.Kind != TestKind.TcpThroughput
            || !session.SourceAddress.Equals(source.IsIPv4MappedToIPv6 ? source.MapToIPv4() : source))
        {
            return false;
        }

        bool valid;
        lock (_helloMac)
        {
            valid = StreamHello.Verify(hello, session.StreamMac);
        }

        if (!valid)
        {
            return false;
        }

        if (await SinkForAsync(token, ct).ConfigureAwait(false) is not { } sink || !_sessions.TryGetArmed(token, out _))
        {
            return false;
        }

        _sessions.NotifyTcpAdmitted(session);
        sink.OnStream(client, index, purpose);
        return true;
    }

    /// <summary>The token's sink, waiting at most 2 s more for the responder to register it; null when it never came.</summary>
    private async Task<ITcpStreamSink?> SinkForAsync(SessionToken token, CancellationToken ct)
    {
        var source = _streams.GetOrAdd(token, _ => NewSinkSource());
        if (source.Task.IsCompletedSuccessfully)
        {
            return source.Task.Result;
        }

        try
        {
            return await source.Task.WaitAsync(s_helloWindow, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
        {
            // Never registered in time (or unregistered meanwhile): drop the waiting slot, not a registered sink.
            if (!source.Task.IsCompleted)
            {
                _streams.TryRemove(new KeyValuePair<SessionToken, TaskCompletionSource<ITcpStreamSink>>(token, source));
            }

            return null;
        }
    }

    [LoggerMessage(EventId = 9130, Level = LogLevel.Information, Message = "TCP data port {Port} listening")]
    private static partial void LogStarted(ILogger logger, int port);

    [LoggerMessage(EventId = 9131, Level = LogLevel.Information, Message = "TCP data port {Port}: no IPv6 listener ({Error}); IPv4 only")]
    private static partial void LogNoIPv6(ILogger logger, int port, SocketError error);

    [LoggerMessage(EventId = 9132, Level = LogLevel.Debug, Message = "TCP data port: an accept failed ({Error})")]
    private static partial void LogAcceptFailed(ILogger logger, SocketError error);

    [LoggerMessage(EventId = 9133, Level = LogLevel.Warning, Message = "TCP data port: {Count} connection(s) still closing after 1 s")]
    private static partial void LogStopSlow(ILogger logger, int count);

    private sealed class Listener(Socket socket, IPEndPoint endPoint)
    {
        public Socket Socket { get; } = socket;

        public IPEndPoint EndPoint { get; } = endPoint;

        public Task? Loop { get; set; }
    }
}
