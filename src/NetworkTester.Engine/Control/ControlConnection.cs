using System.Net;
using System.Net.Security;
using System.Security.Authentication;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Runs;
using NetworkTester.Protocol;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Serialization;

namespace NetworkTester.Engine.Control;

/// <summary>
/// One authenticated control connection: <see cref="SslStream"/> + <see cref="FrameCodec"/> (protocol.md P-3). Frames
/// are numbered per direction from 1; a non-increasing received seq, a bad length or a bad envelope closes it. Once
/// established it answers <c>Ping</c> (never surfaced), replies <c>Error{UnsupportedType}</c> to an unknown type and
/// stays open, sends <c>Ping</c> every 10 s and closes after 30 s without a frame. One internal read loop owns all
/// reads; writes are serialised (G6).
/// </summary>
public sealed partial class ControlConnection : IAsyncDisposable
{
    private const int InboxCapacity = 64;

    private readonly SslStream _stream;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly CancellationTokenSource _closing = new();
    private readonly Channel<Envelope> _inbox = Channel.CreateBounded<Envelope>(new BoundedChannelOptions(InboxCapacity)
    {
        SingleReader = false,
        SingleWriter = true,
    });

    private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private long _sendSeq;
    private long _receiveSeq;
    private long _lastReceivedUtcTicks;
    private int _closeStarted;
    private volatile bool _established;
    private ITimer? _idleTimer;
    private ITimer? _pingTimer;

    internal ControlConnection(SslStream stream, bool isServerSide, Fingerprint remoteFingerprint, IPEndPoint remoteEndPoint, IPEndPoint localEndPoint, TimeProvider time, ILogger logger)
    {
        _stream = stream;
        _time = time;
        _logger = logger;
        IsServerSide = isServerSide;
        RemoteFingerprint = remoteFingerprint;
        RemoteEndPoint = remoteEndPoint;
        LocalEndPoint = localEndPoint;
        NegotiatedProtocol = stream.SslProtocol;
        NegotiatedCipherSuite = stream.NegotiatedCipherSuite;
    }

    /// <summary>"pair" | "test" | "peerLink" | "reachability"; empty until established.</summary>
    public string Purpose { get; private set; } = string.Empty;

    public bool IsServerSide { get; }

    /// <summary>The pinned (or pending) peer; null for an unpaired pairing connection.</summary>
    public DeviceId? RemoteDeviceId { get; private set; }

    public Fingerprint RemoteFingerprint { get; }

    /// <summary>Normalised (G9).</summary>
    public IPEndPoint RemoteEndPoint { get; }

    public IPEndPoint LocalEndPoint { get; }

    public SslProtocols NegotiatedProtocol { get; }

    public TlsCipherSuite NegotiatedCipherSuite { get; }

    /// <summary>The negotiated protocol version (P-6); 0 until established.</summary>
    public int ProtocolVersion { get; private set; }

    /// <summary>Server side: the client's Hello.</summary>
    public HelloBody? RemoteHello { get; private set; }

    /// <summary>Client side: the server's HelloAck.</summary>
    public HelloAckBody? RemoteHelloAck { get; private set; }

    /// <summary>The Hello (client) or HelloAck (server) this side sent: its nonce is half of the CPace sid.</summary>
    internal byte[]? LocalNonce { get; private set; }

    /// <summary>Completes when the connection is closed, for any reason.</summary>
    public Task Completion => _completion.Task;

    public bool IsClosed => Volatile.Read(ref _closeStarted) != 0;

    /// <summary>When the last frame of any type (Ping included) arrived; null before the first (PRP 08 peer-link state).</summary>
    public DateTimeOffset? LastReceivedUtc => Volatile.Read(ref _lastReceivedUtcTicks) is var ticks and > 0 ? new DateTimeOffset(ticks, TimeSpan.Zero) : null;

    /// <summary>A <c>Ping{reply: true}</c> arrived (answers are never surfaced as frames); raised on the read loop.</summary>
    internal event EventHandler? PingReplyReceived;

    /// <summary>Wraps <paramref name="body"/> in the next envelope of this direction and writes it as one frame.</summary>
    public async ValueTask SendAsync<T>(string type, T body, RunId? runId, CancellationToken ct)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _closing.Token);
        try
        {
            await _writeLock.WaitAsync(linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new IOException("The control connection is closed.");
        }

        var failed = false;
        try
        {
            if (IsClosed)
            {
                throw new IOException("The control connection is closed.");
            }

            var envelope = MessageSerializer.Wrap(type, body, runId, _sendSeq + 1);
            try
            {
                await FrameCodec.WriteAsync(_stream, envelope, linked.Token).ConfigureAwait(false);
                _sendSeq++;
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException or AuthenticationException)
            {
                failed = true;
                if (ex is OperationCanceledException && ct.IsCancellationRequested)
                {
                    throw;
                }

                throw new IOException("The control connection is closed.", ex);
            }
        }
        finally
        {
            _writeLock.Release();

            // A half-written frame leaves the stream unusable, also when the caller cancelled mid-write.
            if (failed)
            {
                await CloseAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    /// <summary>The next frame that is not a Ping; null once the connection is closed.</summary>
    public async ValueTask<Envelope?> ReceiveAsync(CancellationToken ct)
    {
        try
        {
            return await _inbox.Reader.ReadAsync(ct).ConfigureAwait(false);
        }
        catch (ChannelClosedException)
        {
            return null;
        }
    }

    public ValueTask SendErrorAsync(string code, string? detail, int? triesLeft, CancellationToken ct) =>
        SendAsync(MessageTypes.Error, new ErrorBody(code, detail, triesLeft), null, ct);

    /// <summary>Lets in-flight writes finish for at most 1 s, then closes. Idempotent; never throws.</summary>
    public async ValueTask CloseAsync(CancellationToken ct)
    {
        if (Interlocked.Exchange(ref _closeStarted, 1) != 0)
        {
            await Completion.WaitAsync(ct).ConfigureAwait(false);
            return;
        }

        var flushed = await _writeLock.WaitAsync(NetworkTesterDefaults.CloseFlushTimeout, CancellationToken.None).ConfigureAwait(false);
        await _closing.CancelAsync().ConfigureAwait(false);
        _idleTimer?.Dispose();
        _pingTimer?.Dispose();
        try
        {
            await _stream.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or AuthenticationException)
        {
            var error = ex.GetType().Name;
            LogCloseError(_logger, RemoteEndPoint, error);
        }
        finally
        {
            if (flushed)
            {
                _writeLock.Release();
            }

            _inbox.Writer.TryComplete();
            _completion.TrySetResult();
        }
    }

    public ValueTask DisposeAsync() => CloseAsync(CancellationToken.None);

    public override string ToString() =>
        $"ControlConnection({(IsServerSide ? "server" : "client")}, {Purpose}, {RemoteEndPoint}, {RemoteFingerprint.ShortForm})";

    /// <summary>Starts the read loop (before Hello: frames are only surfaced).</summary>
    internal void Start() => _ = ReadLoopAsync();

    /// <summary>After Hello / HelloAck: Ping handling, unknown-type replies and the idle / ping timers start.</summary>
    internal void Establish(string purpose, DeviceId? remoteDeviceId, int protocolVersion, HelloBody? remoteHello, HelloAckBody? remoteHelloAck)
    {
        Purpose = purpose;
        RemoteDeviceId = remoteDeviceId;
        ProtocolVersion = protocolVersion;
        RemoteHello = remoteHello;
        RemoteHelloAck = remoteHelloAck;
        _established = true;
        _idleTimer = _time.CreateTimer(_ => OnIdle(), null, NetworkTesterDefaults.ControlIdleTimeout, Timeout.InfiniteTimeSpan);
        _pingTimer = _time.CreateTimer(_ => OnPingDue(), null, NetworkTesterDefaults.PingInterval, NetworkTesterDefaults.PingInterval);
        if (IsClosed)
        {
            _idleTimer.Dispose();
            _pingTimer.Dispose();
        }
    }

    internal void SetLocalNonce(byte[] nonce) => LocalNonce = nonce;

    private async Task ReadLoopAsync()
    {
        var reason = "closed by peer";
        try
        {
            while (!_closing.IsCancellationRequested)
            {
                var envelope = await FrameCodec.ReadAsync(_stream, _closing.Token).ConfigureAwait(false);
                if (envelope is null)
                {
                    break;
                }

                FrameCodec.EnsureSeqIncreasing(_receiveSeq, envelope.Seq);
                _receiveSeq = envelope.Seq;
                Volatile.Write(ref _lastReceivedUtcTicks, _time.GetUtcNow().UtcTicks);
                _idleTimer?.Change(NetworkTesterDefaults.ControlIdleTimeout, Timeout.InfiniteTimeSpan);
                if (_established && await HandledInternallyAsync(envelope).ConfigureAwait(false))
                {
                    continue;
                }

                await _inbox.Writer.WriteAsync(envelope, _closing.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            reason = "closed";
        }
        catch (FrameTooLargeException)
        {
            reason = "bad frame length";
        }
        catch (InvalidDataException)
        {
            reason = "bad envelope or seq";
        }
        catch (JsonException)
        {
            reason = "bad envelope";
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or AuthenticationException)
        {
            reason = "transport " + ex.GetType().Name;
        }

        LogReadLoopEnded(_logger, RemoteEndPoint, reason);
        await CloseAsync(CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>True for a Ping (answered) or an unknown type (Error{UnsupportedType}, kept open) — P-3, P-4.</summary>
    private async ValueTask<bool> HandledInternallyAsync(Envelope envelope)
    {
        if (envelope.Type == MessageTypes.Ping)
        {
            var ping = MessageSerializer.Unwrap<PingBody>(envelope);
            if (!ping.Reply)
            {
                await TrySendAsync(MessageTypes.Ping, new PingBody(Reply: true)).ConfigureAwait(false);
            }
            else
            {
                PingReplyReceived?.Invoke(this, EventArgs.Empty);
            }

            return true;
        }

        if (!MessageTypes.IsKnown(envelope.Type))
        {
            await TrySendAsync(MessageTypes.Error, new ErrorBody(ErrorCodes.UnsupportedType, envelope.Type)).ConfigureAwait(false);
            return true;
        }

        return false;
    }

    private void OnIdle()
    {
        LogIdle(_logger, RemoteEndPoint);
        _ = CloseAsync(CancellationToken.None).AsTask();
    }

    private void OnPingDue() => _ = TrySendAsync(MessageTypes.Ping, new PingBody(Reply: false)).AsTask();

    private async ValueTask TrySendAsync<T>(string type, T body)
    {
        try
        {
            await SendAsync(type, body, null, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException)
        {
            LogSendFailed(_logger, RemoteEndPoint, type);
        }
    }

    [LoggerMessage(EventId = 7030, Level = LogLevel.Debug, Message = "Control connection {Remote} ended: {Reason}")]
    private static partial void LogReadLoopEnded(ILogger logger, IPEndPoint remote, string reason);

    [LoggerMessage(EventId = 7031, Level = LogLevel.Information, Message = "Control connection {Remote} idle for 30 s: closed")]
    private static partial void LogIdle(ILogger logger, IPEndPoint remote);

    [LoggerMessage(EventId = 7032, Level = LogLevel.Debug, Message = "Control connection {Remote}: could not send {Type}")]
    private static partial void LogSendFailed(ILogger logger, IPEndPoint remote, string type);

    [LoggerMessage(EventId = 7033, Level = LogLevel.Debug, Message = "Control connection {Remote}: close error {Error}")]
    private static partial void LogCloseError(ILogger logger, IPEndPoint remote, string error);
}
