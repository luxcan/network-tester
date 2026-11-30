using System.ComponentModel;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Security;
using NetworkTester.Protocol;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Serialization;

namespace NetworkTester.Engine.Control;

/// <summary>
/// The control port (protocol.md P-2, P-5): mutual TLS only from pinned, non-revoked fingerprints — or any non-denied
/// certificate for <c>pair</c> while a pairing window is open, or a pending pin for the pairing dial-back. Anyone else
/// gets no application byte and the socket closes (G4). Per-IP handshake backoff (5 failures a minute), a 5 s
/// handshake timeout (G13), the 8-connection cap and one aggregated "Refused connections" row per source per 5 minutes.
/// Each accepted socket runs on its own task, never on the accept loop.
/// </summary>
public sealed partial class ControlListener : IAsyncDisposable
{
    private const int Backlog = 64;

    private readonly IdentityProvider _identity;
    private readonly PinnedCertificateValidator _pins;
    /// <summary>One handler per purpose; a later registration of the same purpose replaces an earlier one.</summary>
    private readonly Dictionary<string, IControlConnectionHandler> _handlers;
    private readonly LocalHelloFactory _hello;
    private readonly ConnectionRegistry _registry;
    private readonly RefusedConnectionAggregator _refused;
    private readonly HandshakeThrottle _throttle;
    private readonly TimeProvider _time;
    private readonly ILogger<ControlListener> _logger;
    private readonly Lock _lock = new();
    private readonly HashSet<Task> _running = [];
    private readonly HashSet<ControlConnection> _accepted = [];
    private Socket? _socket;
    private CancellationTokenSource? _stopping;
    private Task? _acceptLoop;
    private int _cappedConnections;

    internal ControlListener(
        IdentityProvider identity,
        PinnedCertificateValidator pins,
        IEnumerable<IControlConnectionHandler> handlers,
        LocalHelloFactory hello,
        ConnectionRegistry registry,
        RefusedConnectionAggregator refused,
        TimeProvider time,
        ILogger<ControlListener> logger)
    {
        _identity = identity;
        _pins = pins;
        _handlers = new Dictionary<string, IControlConnectionHandler>(StringComparer.Ordinal);
        foreach (var handler in handlers)
        {
            _handlers[handler.Purpose] = handler;
        }

        _hello = hello;
        _registry = registry;
        _refused = refused;
        _throttle = new HandshakeThrottle(time);
        _time = time;
        _logger = logger;
    }

    /// <summary>A pinned peer completed Hello / HelloAck (PRP 08 / 20: "reached port 47200").</summary>
    public event EventHandler<AuthenticatedConnectionEventArgs>? AuthenticatedConnectionAccepted;

    /// <summary>A connection was refused and counted (TLS failure, throttled, or dropped after TLS). Tests wait on it.</summary>
    internal event EventHandler<IPAddress>? ConnectionRefused;

    /// <summary>The 5 s handshake timer of an accepted socket is armed. Tests wait on it before advancing time.</summary>
    internal event EventHandler<IPAddress>? HandshakeTimerArmed;

    public IPEndPoint? LocalEndPoint { get; private set; }

    /// <summary>Binds and starts accepting. Throws <see cref="SocketException"/> (PRP 08 classifies it).</summary>
    public void Start(IPEndPoint bindTo)
    {
        ArgumentNullException.ThrowIfNull(bindTo);
        lock (_lock)
        {
            if (_socket is not null)
            {
                throw new InvalidOperationException("The control listener is already started.");
            }

            // Built once per start, not per accepted socket: a connection flood must not cost a context each.
            var certificateContext = TlsOptions.CertificateContext(_identity.Current);
            var socket = new Socket(bindTo.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { ExclusiveAddressUse = true };
            try
            {
                socket.Bind(bindTo);
                socket.Listen(Backlog);
            }
            catch
            {
                socket.Dispose();
                throw;
            }

            _socket = socket;
            LocalEndPoint = AddressNormalizer.Normalize(socket.LocalEndPoint);
            _stopping = new CancellationTokenSource();
            _acceptLoop = AcceptLoopAsync(socket, certificateContext, _stopping.Token);
        }

        LogListening(_logger, LocalEndPoint);
    }

    /// <summary>Stops accepting and closes every connection this listener accepted. Idempotent.</summary>
    public async ValueTask StopAsync()
    {
        Socket? socket;
        CancellationTokenSource? stopping;
        Task? acceptLoop;
        lock (_lock)
        {
            (socket, stopping, acceptLoop) = (_socket, _stopping, _acceptLoop);
            (_socket, _stopping, _acceptLoop) = (null, null, null);
        }

        if (socket is null || stopping is null)
        {
            return;
        }

        await stopping.CancelAsync().ConfigureAwait(false);
        socket.Dispose();
        ControlConnection[] open;
        Task[] running;
        lock (_lock)
        {
            open = [.. _accepted];
            running = [.. _running];
        }

        foreach (var connection in open)
        {
            await connection.CloseAsync(CancellationToken.None).ConfigureAwait(false);
        }

        await Task.WhenAll(running.Append(acceptLoop ?? Task.CompletedTask)).ConfigureAwait(false);
        stopping.Dispose();
        LocalEndPoint = null;
    }

    /// <summary>Revoke kills open sessions at once (FEATURES 2.1): every open connection with that fingerprint, both directions.</summary>
    public async ValueTask CloseConnectionsAsync(Fingerprint fingerprint)
    {
        foreach (var connection in _registry.ByFingerprint(fingerprint))
        {
            await connection.CloseAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    public ValueTask DisposeAsync() => StopAsync();

    private static bool PurposeAllowed(CertificateVerdict verdict, string purpose, bool pairingWindowOpen) => verdict switch
    {
        CertificateVerdict.Pinned => purpose is ControlPurposes.Test or ControlPurposes.PeerLink or ControlPurposes.Reachability
            || (purpose == ControlPurposes.Pair && pairingWindowOpen),
        CertificateVerdict.Pending => purpose == ControlPurposes.Reachability,
        CertificateVerdict.PairOnly => purpose == ControlPurposes.Pair,
        _ => false,
    };

    private async Task AcceptLoopAsync(Socket socket, SslStreamCertificateContext certificateContext, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            Socket accepted;
            try
            {
                accepted = await socket.AcceptAsync(stop).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (SocketException ex)
            {
                LogAcceptFailed(_logger, ex.SocketErrorCode);
                continue;
            }

            var task = Task.Run(() => ServeAsync(accepted, certificateContext, stop), CancellationToken.None);
            lock (_lock)
            {
                _running.Add(task);
            }

            _ = task.ContinueWith(
                done =>
                {
                    lock (_lock)
                    {
                        _running.Remove(done);
                    }
                },
                TaskScheduler.Default);
        }
    }

    private async Task ServeAsync(Socket socket, SslStreamCertificateContext certificateContext, CancellationToken stop)
    {
        IPEndPoint remote;
        IPEndPoint local;
        try
        {
            remote = AddressNormalizer.Normalize(socket.RemoteEndPoint);
            local = AddressNormalizer.Normalize(socket.LocalEndPoint);
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException or InvalidOperationException)
        {
            socket.Dispose();
            return;
        }

        if (_throttle.IsBlocked(remote.Address))
        {
            socket.Dispose();
            Refuse(remote.Address, "throttled", default);
            return;
        }

        if (!_throttle.TryBeginHandshake(remote.Address))
        {
            socket.Dispose();
            Refuse(remote.Address, "too many handshakes in progress", default);
            return;
        }

        ControlConnection? connection;
        try
        {
            connection = await AuthenticateAsync(socket, remote, local, certificateContext, stop).ConfigureAwait(false);
        }
        finally
        {
            _throttle.EndHandshake(remote.Address);
        }

        if (connection is null)
        {
            return;
        }

        lock (_lock)
        {
            _accepted.Add(connection);
        }

        try
        {
            await AdmitAsync(connection, remote, stop).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException or InvalidDataException or JsonException)
        {
            var error = ex.GetType().Name;
            LogConnectionEnded(_logger, remote, error);
        }
        catch (Exception ex)
        {
            // A handler fault (e.g. a store write) ends this connection only: logged here, never left to fail StopAsync.
            LogHandlerFailed(_logger, remote, ex.GetType().Name, ex);
        }
        finally
        {
            await connection.CloseAsync(CancellationToken.None).ConfigureAwait(false);
            lock (_lock)
            {
                _accepted.Remove(connection);
            }
        }
    }

    /// <summary>
    /// TLS with the pin check inside the handshake; null when the client was refused (nothing sent, G4). Never throws:
    /// the socket is closed on every path that returns null.
    /// </summary>
    private async Task<ControlConnection?> AuthenticateAsync(Socket socket, IPEndPoint remote, IPEndPoint local, SslStreamCertificateContext certificateContext, CancellationToken stop)
    {
        var clientFingerprint = default(Fingerprint);
        SslStream? stream = null;
        try
        {
            stream = new SslStream(new NetworkStream(socket, ownsSocket: true), leaveInnerStreamOpen: false);
            var options = TlsOptions.Server(certificateContext, presented =>
            {
                clientFingerprint = presented;
                return _pins.Classify(presented).IsAccepted;
            });
            using var timeout = new CancellationTokenSource(NetworkTesterDefaults.HandshakeTimeout, _time);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, stop);
            HandshakeTimerArmed?.Invoke(this, remote.Address);
            await stream.AuthenticateAsServerAsync(options, linked.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is AuthenticationException or IOException or OperationCanceledException or Win32Exception or ObjectDisposedException)
        {
            await CloseUnauthenticatedAsync(stream, socket).ConfigureAwait(false);
            if (!stop.IsCancellationRequested)
            {
                _throttle.RecordFailure(remote.Address);
                Refuse(remote.Address, "handshake failed", clientFingerprint);
            }

            return null;
        }
        catch (Exception ex)
        {
            // Anything else (a certificate or platform fault) ends this socket only: logged, closed, never thrown.
            LogHandshakeError(_logger, remote, ex.GetType().Name, ex);
            await CloseUnauthenticatedAsync(stream, socket).ConfigureAwait(false);
            Refuse(remote.Address, "handshake error", clientFingerprint);
            return null;
        }

        if (!CipherSuitePolicy.IsAllowed(stream))
        {
            LogSuiteRefused(_logger, remote, stream.SslProtocol, stream.NegotiatedCipherSuite);
            await stream.DisposeAsync().ConfigureAwait(false);
            Refuse(remote.Address, "cipher suite", clientFingerprint);
            return null;
        }

        var connection = new ControlConnection(stream, isServerSide: true, clientFingerprint, remote, local, _time, _logger);
        connection.Start();
        return connection;
    }

    private static async ValueTask CloseUnauthenticatedAsync(SslStream? stream, Socket socket)
    {
        if (stream is null)
        {
            socket.Dispose();
            return;
        }

        await stream.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>Hello → purpose and identity checks → version → cap → HelloAck → the purpose's handler.</summary>
    private async Task AdmitAsync(ControlConnection connection, IPEndPoint remote, CancellationToken stop)
    {
        var hello = await ReadHelloAsync(connection, stop).ConfigureAwait(false);
        var fingerprint = connection.RemoteFingerprint;

        // Classified again: a revoke or a closed window between the handshake and the Hello wins.
        var verdict = _pins.Classify(fingerprint);
        var purpose = hello is null ? null : ControlPurposes.FromWire(hello.Purpose);
        if (hello is null || purpose is null || !PurposeAllowed(verdict, purpose, _pins.PairingWindowOpen) || !IdentityMatches(verdict, hello))
        {
            Refuse(remote.Address, "not admitted after TLS", fingerprint);
            return;
        }

        var version = ProtocolVersions.Choose(hello.MinVersion, hello.MaxVersion);
        if (version is null)
        {
            await connection.SendErrorAsync(ErrorCodes.UnsupportedVersion, ProtocolVersions.RangeText, null, stop).ConfigureAwait(false);
            return;
        }

        if (!_handlers.TryGetValue(purpose, out var handler))
        {
            LogNoHandler(_logger, remote, purpose);
            return;
        }

        if (!TryEnterCap(purpose))
        {
            await connection.SendErrorAsync(ErrorCodes.Internal, "too many connections", null, stop).ConfigureAwait(false);
            return;
        }

        try
        {
            var ack = await _hello.CreateHelloAckAsync(version.Value, remote.Address.ToString(), stop).ConfigureAwait(false);
            await connection.SendAsync(MessageTypes.HelloAck, ack, null, stop).ConfigureAwait(false);
            connection.SetLocalNonce(ack.Nonce);
            var peer = verdict switch
            {
                CertificateVerdict.Pinned p => p.Peer,
                CertificateVerdict.Pending p => p.Peer,
                _ => (DeviceId?)null,
            };
            connection.Establish(purpose, peer, version.Value, hello, null);
            _registry.Add(connection);
            if (verdict is CertificateVerdict.Pinned pinned)
            {
                AuthenticatedConnectionAccepted?.Invoke(this, new AuthenticatedConnectionEventArgs(pinned.Peer, purpose, LocalEndPoint?.Port ?? 0, _time.GetUtcNow()));
            }

            await handler.HandleAsync(connection, stop).ConfigureAwait(false);
        }
        finally
        {
            ExitCap(purpose);
        }
    }

    private async Task<HelloBody?> ReadHelloAsync(ControlConnection connection, CancellationToken stop)
    {
        using var timeout = new CancellationTokenSource(NetworkTesterDefaults.HandshakeTimeout, _time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, stop);
        Envelope? first;
        try
        {
            first = await connection.ReceiveAsync(linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested)
        {
            return null;
        }

        if (first is null || first.Type != MessageTypes.Hello)
        {
            return null;
        }

        try
        {
            var hello = MessageSerializer.Unwrap<HelloBody>(first);
            return hello.DeviceId == Guid.Empty ? null : hello;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            return null;
        }
    }

    private static bool IdentityMatches(CertificateVerdict verdict, HelloBody hello) => verdict switch
    {
        CertificateVerdict.Pinned p => p.Peer.Value == hello.DeviceId,
        CertificateVerdict.Pending p => p.Peer.Value == hello.DeviceId,
        _ => true,
    };

    private bool TryEnterCap(string purpose)
    {
        if (!ControlPurposes.IsCapped(purpose))
        {
            return true;
        }

        lock (_lock)
        {
            if (_cappedConnections >= NetworkTesterDefaults.MaxControlConnections)
            {
                return false;
            }

            _cappedConnections++;
            return true;
        }
    }

    private void ExitCap(string purpose)
    {
        if (!ControlPurposes.IsCapped(purpose))
        {
            return;
        }

        lock (_lock)
        {
            _cappedConnections--;
        }
    }

    /// <summary>Counted for the aggregated Activity row; logged with the short fingerprint and the source IP only.</summary>
    private void Refuse(IPAddress source, string why, Fingerprint fingerprint)
    {
        LogRefused(_logger, source, why, fingerprint.ShortForm);
        _refused.Count(source);
        ConnectionRefused?.Invoke(this, source);
    }

    [LoggerMessage(EventId = 7040, Level = LogLevel.Information, Message = "Control listener on {EndPoint}")]
    private static partial void LogListening(ILogger logger, IPEndPoint? endPoint);

    [LoggerMessage(EventId = 7041, Level = LogLevel.Information, Message = "Refused a control connection from {Source} ({Why}), certificate {Fingerprint}")]
    private static partial void LogRefused(ILogger logger, IPAddress source, string why, string fingerprint);

    [LoggerMessage(EventId = 7042, Level = LogLevel.Warning, Message = "Closed {Remote}: {Protocol} suite {Suite} is outside the allowed list")]
    private static partial void LogSuiteRefused(ILogger logger, IPEndPoint remote, SslProtocols protocol, TlsCipherSuite suite);

    [LoggerMessage(EventId = 7043, Level = LogLevel.Warning, Message = "No handler for purpose {Purpose} from {Remote}")]
    private static partial void LogNoHandler(ILogger logger, IPEndPoint remote, string purpose);

    [LoggerMessage(EventId = 7044, Level = LogLevel.Debug, Message = "Connection from {Remote} ended: {Error}")]
    private static partial void LogConnectionEnded(ILogger logger, IPEndPoint remote, string error);

    [LoggerMessage(EventId = 7046, Level = LogLevel.Warning, Message = "Connection from {Remote} failed in its handler: {Error}")]
    private static partial void LogHandlerFailed(ILogger logger, IPEndPoint remote, string error, Exception exception);

    [LoggerMessage(EventId = 7047, Level = LogLevel.Warning, Message = "TLS handshake with {Remote} failed unexpectedly: {Error}")]
    private static partial void LogHandshakeError(ILogger logger, IPEndPoint remote, string error, Exception exception);

    [LoggerMessage(EventId = 7045, Level = LogLevel.Warning, Message = "Accept failed: {Error}")]
    private static partial void LogAcceptFailed(ILogger logger, SocketError error);
}
