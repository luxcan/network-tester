using System.ComponentModel;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Clock;
using NetworkTester.Engine.Security;
using NetworkTester.Protocol;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Serialization;

namespace NetworkTester.Engine.Control;

/// <summary>
/// Dials a device's control port and reports every failure as one P-11 layer with its exact text: DNS, no route,
/// refused, timed out, then TLS (identity changed when the certificate is not the pin), then Hello / HelloAck
/// (version mismatch, not paired when the server drops this device after TLS — G3).
/// </summary>
public sealed partial class ControlDialer : IControlDialer
{
    private readonly IdentityProvider _identity;
    private readonly PinnedCertificateValidator _pins;
    private readonly LocalHelloFactory _hello;
    private readonly IClockCheckService _clock;
    private readonly ConnectionRegistry _registry;
    private readonly ISocketConnector _connector;
    private readonly TimeProvider _time;
    private readonly ILogger<ControlDialer> _logger;

    internal ControlDialer(
        IdentityProvider identity,
        PinnedCertificateValidator pins,
        LocalHelloFactory hello,
        IClockCheckService clock,
        ConnectionRegistry registry,
        ISocketConnector connector,
        TimeProvider time,
        ILogger<ControlDialer> logger)
    {
        _identity = identity;
        _pins = pins;
        _hello = hello;
        _clock = clock;
        _registry = registry;
        _connector = connector;
        _time = time;
        _logger = logger;
    }

    public async Task<DialOutcome> DialAsync(DialRequest request, CancellationToken ct)
    {
        Validate(request);
        var addresses = await HostResolver.ResolveAsync(request.Host, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        if (addresses.Count == 0)
        {
            return Fail(DialFailure.DnsFailed, request);
        }

        IPAddress? bind = null;
        if (!string.IsNullOrWhiteSpace(request.BindAddress) && IPAddress.TryParse(request.BindAddress, out var parsed))
        {
            bind = parsed;
        }

        DialFailure? worst = null;
        foreach (var address in addresses)
        {
            var (socket, failure) = await ConnectAsync(new IPEndPoint(address, request.Port), bind, ct).ConfigureAwait(false);
            if (socket is not null)
            {
                return await HandshakeAsync(socket, request, ct).ConfigureAwait(false);
            }

            worst = Precedence(worst, failure!.Value);
        }

        return Fail(worst ?? DialFailure.NoRoute, request);
    }

    private static void Validate(DialRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Host);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.DisplayName);
        ArgumentOutOfRangeException.ThrowIfLessThan(request.Port, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(request.Port, 65_535);
        if (!ControlPurposes.IsKnown(request.Purpose))
        {
            throw new ArgumentException("Unknown connection purpose.", nameof(request));
        }

        if (request.Purpose != ControlPurposes.Pair && request.ExpectedPeer is null)
        {
            throw new ArgumentException("Only a pairing connection may dial an unpinned device.", nameof(request));
        }
    }

    /// <summary>When several addresses fail: Refused &gt; NoRoute &gt; TimedOut (a refusal proves the host is up).</summary>
    private static DialFailure Precedence(DialFailure? current, DialFailure next)
    {
        static int Rank(DialFailure failure) => failure switch
        {
            DialFailure.Refused => 3,
            DialFailure.NoRoute => 2,
            _ => 1,
        };

        return current is { } c && Rank(c) >= Rank(next) ? c : next;
    }

    private DialOutcome Fail(DialFailure failure, DialRequest request, string? remoteVersion = null, string? remoteErrorCode = null)
    {
        LogDialFailed(_logger, request.Host, request.Port, request.Purpose, failure);
        return DialOutcome.Failed(failure, DialFailureMessages.For(failure, request, remoteVersion), remoteErrorCode);
    }

    private async Task<(Socket? Socket, DialFailure? Failure)> ConnectAsync(IPEndPoint remote, IPAddress? bind, CancellationToken ct)
    {
        using var timeout = new CancellationTokenSource(NetworkTesterDefaults.ControlConnectTimeout, _time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, ct);
        try
        {
            return (await _connector.ConnectAsync(remote, bind, linked.Token).ConfigureAwait(false), null);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (null, DialFailure.TimedOut);
        }
        catch (SocketException ex)
        {
            return (null, ex.SocketErrorCode switch
            {
                SocketError.ConnectionRefused => DialFailure.Refused,
                SocketError.TimedOut => DialFailure.TimedOut,
                _ => DialFailure.NoRoute,
            });
        }
    }

    private async Task<DialOutcome> HandshakeAsync(Socket socket, DialRequest request, CancellationToken ct)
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
            return Fail(DialFailure.NoRoute, request);
        }

        var pinKnown = request.Purpose != ControlPurposes.Pair;
        var identityChanged = false;
        var serverFingerprint = default(Fingerprint);
        var stream = new SslStream(new NetworkStream(socket, ownsSocket: true), leaveInnerStreamOpen: false);
        var options = TlsOptions.Client(_identity.Current, request.Host, presented =>
        {
            serverFingerprint = presented;
            if (!pinKnown)
            {
                return !_pins.IsDenied(presented);
            }

            identityChanged = !_pins.IsExpected(presented, request.ExpectedPeer!.Value);
            return !identityChanged;
        });

        using (var timeout = new CancellationTokenSource(NetworkTesterDefaults.HandshakeTimeout, _time))
        using (var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, ct))
        {
            try
            {
                await stream.AuthenticateAsClientAsync(options, linked.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is AuthenticationException or IOException or OperationCanceledException or Win32Exception or ObjectDisposedException)
            {
                await stream.DisposeAsync().ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                return Fail(identityChanged ? DialFailure.IdentityChanged : pinKnown ? DialFailure.NotPaired : DialFailure.TlsFailed, request);
            }
        }

        if (!CipherSuitePolicy.IsAllowed(stream))
        {
            LogSuiteRefused(_logger, remote, stream.SslProtocol, stream.NegotiatedCipherSuite);
            await stream.DisposeAsync().ConfigureAwait(false);
            return Fail(DialFailure.TlsFailed, request);
        }

        var connection = new ControlConnection(stream, isServerSide: false, serverFingerprint, remote, local, _time, _logger);
        connection.Start();
        DialOutcome outcome;
        try
        {
            outcome = await HelloAsync(connection, request, pinKnown, ct).ConfigureAwait(false);
        }
        catch
        {
            await connection.CloseAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }

        if (!outcome.Succeeded)
        {
            await connection.CloseAsync(CancellationToken.None).ConfigureAwait(false);
        }

        return outcome;
    }

    /// <summary>Hello → HelloAck (or Error). "Closed before HelloAck" is the server dropping this device (G3).</summary>
    private async Task<DialOutcome> HelloAsync(ControlConnection connection, DialRequest request, bool pinKnown, CancellationToken ct)
    {
        var dropped = pinKnown ? DialFailure.NotPaired : DialFailure.TlsFailed;
        Envelope? reply;
        try
        {
            var hello = await _hello.CreateHelloAsync(request.Purpose, ct).ConfigureAwait(false);
            connection.SetLocalNonce(hello.Nonce);
            await connection.SendAsync(MessageTypes.Hello, hello, null, ct).ConfigureAwait(false);
            using var timeout = new CancellationTokenSource(NetworkTesterDefaults.HandshakeTimeout, _time);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, ct);
            reply = await connection.ReceiveAsync(linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return Fail(dropped, request);
        }
        catch (IOException)
        {
            return Fail(dropped, request);
        }

        if (reply is null)
        {
            return Fail(dropped, request);
        }

        try
        {
            if (reply.Type == MessageTypes.Error)
            {
                // An Error is an authenticated answer, not a drop: "Not paired there" is only "closed before HelloAck".
                var error = MessageSerializer.Unwrap<ErrorBody>(reply);
                return error.Code switch
                {
                    ErrorCodes.UnsupportedVersion => Fail(DialFailure.VersionMismatch, request, error.Detail, error.Code),
                    ErrorCodes.Internal => Fail(DialFailure.TooManyConnections, request, remoteErrorCode: error.Code),
                    _ => Fail(DialFailure.TlsFailed, request, remoteErrorCode: error.Code),
                };
            }

            if (reply.Type != MessageTypes.HelloAck)
            {
                return Fail(DialFailure.TlsFailed, request);
            }

            var ack = MessageSerializer.Unwrap<HelloAckBody>(reply);
            if (ack.ChosenVersion is < ProtocolVersions.Min or > ProtocolVersions.Max)
            {
                return Fail(DialFailure.VersionMismatch, request, ack.ChosenVersion.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            if (ack.DeviceId == Guid.Empty || (request.ExpectedPeer is { } expected && expected.Value != ack.DeviceId))
            {
                return Fail(DialFailure.IdentityChanged, request);
            }

            connection.Establish(request.Purpose, pinKnown ? request.ExpectedPeer : null, ack.ChosenVersion, null, ack);
            if (pinKnown && request.ExpectedPeer is { } peer)
            {
                // The paired peer's own SNTP check, for the clock cross-check (PRP 12 step 14).
                // The stored name (as PeerLinkManager and RunSession use), never the wire's self-declared one.
                _clock.ReportPeerOwnCheck(peer, request.DisplayName, ClockStatusMapper.OwnCheckOf(ack.Clock, request.DisplayName));
            }

            _registry.Add(connection);
            LogDialled(_logger, connection.RemoteEndPoint, request.Purpose, connection.NegotiatedProtocol);
            return DialOutcome.Success(connection);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            return Fail(DialFailure.TlsFailed, request);
        }
    }

    [LoggerMessage(EventId = 7050, Level = LogLevel.Information, Message = "Dial {Host}:{Port} ({Purpose}) failed: {Failure}")]
    private static partial void LogDialFailed(ILogger logger, string host, int port, string purpose, DialFailure failure);

    [LoggerMessage(EventId = 7051, Level = LogLevel.Information, Message = "Connected to {Remote} ({Purpose}) over {Protocol}")]
    private static partial void LogDialled(ILogger logger, IPEndPoint remote, string purpose, SslProtocols protocol);

    [LoggerMessage(EventId = 7052, Level = LogLevel.Warning, Message = "Closed {Remote}: {Protocol} suite {Suite} is outside the allowed list")]
    private static partial void LogSuiteRefused(ILogger logger, IPEndPoint remote, SslProtocols protocol, TlsCipherSuite suite);
}
