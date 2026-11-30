using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Clock;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Sessions;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Serialization;

namespace NetworkTester.Engine.Peers;

/// <summary>
/// One long-lived <c>peerLink</c> control connection per paired peer while both apps are open (P-5): the designated
/// dialler (the side that can dial; both can → the lower <see cref="DeviceId"/>, G8) dials and re-dials with backoff
/// 5, 10, 20, 40, 60 s; the other side waits for it and, if it can dial too, makes a classification dial every 30 s
/// while there is no link (a full TLS + Hello dial, never a bare TCP probe, G9). Each link carries Ping (the
/// connection's own), PeerStatus, AddressAnnounce and Bye; other frame types go to the registered
/// <see cref="IPeerLinkMessageHandler"/>s. Two links for one pair: the designated dialler's is kept.
/// </summary>
public sealed partial class PeerLinkManager : IEngineComponent, IAsyncDisposable
{
    private static readonly TimeSpan[] s_backoff =
    [
        NetworkTesterDefaults.PeerLinkRedialMin,
        TimeSpan.FromSeconds(10),
        TimeSpan.FromSeconds(20),
        TimeSpan.FromSeconds(40),
        NetworkTesterDefaults.PeerLinkRedialMax,
    ];

    private static readonly TimeSpan s_classifyEvery = NetworkTesterDefaults.HeartbeatInterval;

    private readonly IDeviceStore _devices;
    private readonly IControlDialer _dialer;
    private readonly IActivityLog _activity;
    private readonly HeavyLease _lease;
    private readonly IClockCheckService _clock;
    private readonly Dictionary<string, IPeerLinkMessageHandler> _handlers = new(StringComparer.Ordinal);
    private readonly TimeProvider _time;
    private readonly ILogger<PeerLinkManager> _logger;
    private readonly ConcurrentDictionary<DeviceId, PeerWorker> _workers = new();
    private readonly ConcurrentDictionary<DeviceId, PeerLinkFacts> _facts = new();
    private readonly ConcurrentDictionary<(DeviceId Peer, string Type), TaskCompletionSource<Envelope>> _waiters = new();
    private readonly SemaphoreSlim _reconcile = new(1, 1);
    private readonly Lock _clockSendLock = new();
    private long? _lastClockSendTimestamp;
    private ITimer? _clockSendTimer;
    private CancellationTokenSource _stopping = new();
    private ITimer? _reconcileTimer;
    private volatile bool _running;

    internal PeerLinkManager(
        IDeviceStore devices,
        IControlDialer dialer,
        IActivityLog activity,
        HeavyLease lease,
        IClockCheckService clock,
        IEnumerable<IPeerLinkMessageHandler> handlers,
        TimeProvider time,
        ILogger<PeerLinkManager> logger)
    {
        _devices = devices;
        _dialer = dialer;
        _activity = activity;
        _lease = lease;
        _clock = clock;
        foreach (var handler in handlers)
        {
            foreach (var type in handler.Types)
            {
                _handlers[type] = handler;
            }
        }

        _time = time;
        _logger = logger;
        _lease.Changed += OnLeaseChanged;
        _clock.Changed += OnClockChanged;
    }

    /// <summary>A peer's facts changed (connected, dropped, Bye, a dial failed, PeerStatus) or the set of peers did.</summary>
    internal event EventHandler<PeerLinkFactsChangedEventArgs>? FactsChanged;

    /// <summary>A redial (or classification dial) is scheduled after the given delay. Tests read the backoff from it.</summary>
    internal event EventHandler<TimeSpan>? RedialScheduled;

    public int Order => 300;

    public bool IsConnected(DeviceId peer) => _workers.TryGetValue(peer, out var worker) && worker.Link is { IsClosed: false };

    /// <summary>Sends one frame on the peer's link; false when there is no open link (or the write failed).</summary>
    public ValueTask<bool> TrySendAsync<T>(DeviceId peer, string type, T body, CancellationToken ct) => TrySendAsync(peer, type, body, null, ct);

    /// <summary>As above, with the run id of the envelope (PRP 14: the monitoring segment the frame belongs to).</summary>
    internal async ValueTask<bool> TrySendAsync<T>(DeviceId peer, string type, T body, RunId? runId, CancellationToken ct)
    {
        if (!_workers.TryGetValue(peer, out var worker) || worker.Link is not { IsClosed: false } link)
        {
            return false;
        }

        try
        {
            await link.SendAsync(type, body, runId, ct).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            return false;
        }
    }

    public async Task StartAsync(CancellationToken ct)
    {
        if (_running)
        {
            return;
        }

        _running = true;
        if (_stopping.IsCancellationRequested)
        {
            _stopping.Dispose();
            _stopping = new CancellationTokenSource();
        }

        await ReconcileAsync(ct).ConfigureAwait(false);
        _reconcileTimer = _time.CreateTimer(_ => _ = ReconcileQuietlyAsync(), null, NetworkTesterDefaults.HeartbeatInterval, NetworkTesterDefaults.HeartbeatInterval);
    }

    /// <summary>App close: <c>Bye{appClosing}</c> on every link at once, at most 1 s, then every link closes.</summary>
    public async Task StopAsync(EngineStopReason reason, CancellationToken ct)
    {
        if (!_running)
        {
            return;
        }

        _running = false;
        _reconcileTimer?.Dispose();

        // Bye first: cancelling the link loops closes their connections, and a Bye that loses that race never leaves.
        var links = _workers.Values.Select(w => w.Link).OfType<ControlConnection>().ToList();
        await Task.WhenAll(links.Select(link => ByeAndCloseAsync(link, ByeReason.AppClosing))).ConfigureAwait(false);
        await _stopping.CancelAsync().ConfigureAwait(false);
        var loops = _workers.Values.Select(w => w.Loop).OfType<Task>().ToList();
        await Task.WhenAny(Task.WhenAll(loops), Task.Delay(NetworkTesterDefaults.StopWithin, CancellationToken.None)).ConfigureAwait(false);
        _workers.Clear();
    }

    public async ValueTask DisposeAsync()
    {
        _lease.Changed -= OnLeaseChanged;
        _clock.Changed -= OnClockChanged;
        lock (_clockSendLock)
        {
            _clockSendTimer?.Dispose();
            _clockSendTimer = null;
        }

        await StopAsync(EngineStopReason.AppClosing, CancellationToken.None).ConfigureAwait(false);
        _reconcile.Dispose();
        _stopping.Dispose();
    }

    /// <summary>The facts of one peer, with the time of the last frame (Ping included) read live from its link.</summary>
    internal PeerLinkFacts FactsOf(DeviceId peer)
    {
        var facts = _facts.GetValueOrDefault(peer) ?? PeerLinkFacts.None(peer);
        if (_workers.TryGetValue(peer, out var worker) && worker.Link is { IsClosed: false } link)
        {
            return facts with { Connected = true, LastFrameUtc = link.LastReceivedUtc ?? facts.LastFrameUtc };
        }

        return facts with { Connected = false };
    }

    /// <summary>Sends <paramref name="type"/> and waits for the peer's <paramref name="replyType"/> on the same link; null on timeout or no link.</summary>
    internal ValueTask<Envelope?> RequestAsync<T>(DeviceId peer, string type, T body, string replyType, TimeSpan timeout, CancellationToken ct) =>
        RequestAsync(peer, type, body, null, [replyType], timeout, ct);

    /// <summary>
    /// Sends <paramref name="type"/> (with a run id: PRP 14's monitoring segments) and waits for the first of the peer's
    /// <paramref name="replyTypes"/> on the same link (TestAccept or TestReject or Error); null on timeout or no link.
    /// </summary>
    internal async ValueTask<Envelope?> RequestAsync<T>(DeviceId peer, string type, T body, RunId? runId, IReadOnlyList<string> replyTypes, TimeSpan timeout, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(replyTypes);
        var waiter = new TaskCompletionSource<Envelope>(TaskCreationOptions.RunContinuationsAsynchronously);
        var added = new List<string>(replyTypes.Count);
        try
        {
            foreach (var replyType in replyTypes)
            {
                if (!_waiters.TryAdd((peer, replyType), waiter))
                {
                    throw new InvalidOperationException($"A {replyType} is already awaited from this peer.");
                }

                added.Add(replyType);
            }

            if (!await TrySendAsync(peer, type, body, runId, ct).ConfigureAwait(false))
            {
                return null;
            }

            return await waiter.Task.WaitAsync(timeout, ct).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return null;
        }
        finally
        {
            foreach (var replyType in added)
            {
                _waiters.TryRemove(new KeyValuePair<(DeviceId, string), TaskCompletionSource<Envelope>>((peer, replyType), waiter));
            }
        }
    }

    /// <summary>The address the peer's open link comes from (or goes to); null without a link.</summary>
    internal IPAddress? RemoteAddressOf(DeviceId peer) =>
        _workers.TryGetValue(peer, out var worker) && worker.Link is { IsClosed: false } link ? link.RemoteEndPoint.Address : null;

    /// <summary>
    /// P-5 / M-22: the side that dials the pair's link is its designated monitoring initiator: the side that can dial,
    /// the lower <see cref="DeviceId"/> when both can.
    /// </summary>
    internal static bool IsDesignatedDialler(LocalDevice local, PeerDevice peer)
    {
        ArgumentNullException.ThrowIfNull(local);
        ArgumentNullException.ThrowIfNull(peer);
        return RoleOf(local, peer) == DialRole.Designated;
    }

    /// <summary>The peer hears this device's PeerStatus again now (its monitoring tick for the pair changed, PRP 14).</summary>
    internal async Task SendStatusAsync(DeviceId peer, CancellationToken ct)
    {
        if (IsConnected(peer))
        {
            await TrySendAsync(peer, MessageTypes.PeerStatus, await LocalStatusAsync(peer, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        }
    }

    /// <summary>FEATURES 2.1 Peer address changes: every connected peer hears the new address.</summary>
    internal async Task AnnounceAddressAsync(string address, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(address);
        foreach (var peer in _workers.Keys)
        {
            await TrySendAsync(peer, MessageTypes.AddressAnnounce, new AddressAnnounceBody(address), ct).ConfigureAwait(false);
        }
    }

    /// <summary>After a rename: <c>Bye{done}</c> and close every link, so the re-dialled Hello carries the new name.</summary>
    internal async Task RecycleAsync(CancellationToken ct)
    {
        var links = _workers.Values.Select(w => w.Link).OfType<ControlConnection>().ToList();
        await Task.WhenAll(links.Select(link => ByeAndCloseAsync(link, ByeReason.Done))).ConfigureAwait(false);
    }

    /// <summary>Picks up paired, re-addressed and revoked peers now (pairing, Edit device, revoke) instead of at the next 30 s pass.</summary>
    internal async Task ReconcileAsync(CancellationToken ct)
    {
        await _reconcile.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!_running)
            {
                return;
            }

            var local = await _devices.GetLocalAsync(ct).ConfigureAwait(false);
            if (local is null)
            {
                return;
            }

            var peers = await _devices.ListPeersAsync(includeRevoked: true, ct).ConfigureAwait(false);
            foreach (var peer in peers)
            {
                if (peer.IsRevoked)
                {
                    await RemoveAsync(peer.Id).ConfigureAwait(false);
                    continue;
                }

                var worker = _workers.GetOrAdd(peer.Id, _ => new PeerWorker(peer.Id));
                var moved = worker.Peer is { } before
                    && (!string.Equals(before.AdvertisedAddress, peer.AdvertisedAddress, StringComparison.OrdinalIgnoreCase) || before.DialDirections != peer.DialDirections);
                worker.Peer = peer;
                worker.Role = RoleOf(local, peer);
                if (worker.Loop is null && worker.Role != DialRole.Never)
                {
                    worker.Loop = Task.Run(() => DialLoopAsync(worker, _stopping.Token), CancellationToken.None);
                }
                else if (moved)
                {
                    // A new address is tried now, not after the rest of the backoff.
                    worker.Wake();
                }
            }

            foreach (var gone in _workers.Keys.Where(id => peers.All(p => p.Id != id)).ToList())
            {
                await RemoveAsync(gone).ConfigureAwait(false);
            }
        }
        finally
        {
            _reconcile.Release();
        }

        FactsChanged?.Invoke(this, new PeerLinkFactsChangedEventArgs(null));
    }

    /// <summary>A peer was revoked or removed: its dial loop ends and its link closes with <c>Bye{revoked}</c>.</summary>
    internal async Task RemoveAsync(DeviceId peer)
    {
        if (!_workers.TryRemove(peer, out var worker))
        {
            return;
        }

        // Bye before the cancel, which would close the link under it.
        if (worker.Link is { } link)
        {
            await ByeAndCloseAsync(link, ByeReason.Revoked).ConfigureAwait(false);
        }

        await worker.Cancel.CancelAsync().ConfigureAwait(false);
    }

    /// <summary>The <c>peerLink</c> purpose on the listener: an inbound link from a pinned peer, kept until it closes.</summary>
    internal async Task ServeInboundAsync(ControlConnection connection, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(connection);
        if (connection.RemoteDeviceId is not { } peer)
        {
            return;
        }

        if (!_workers.TryGetValue(peer, out var worker))
        {
            await ReconcileAsync(ct).ConfigureAwait(false);
            if (!_workers.TryGetValue(peer, out worker))
            {
                await ByeAndCloseAsync(connection, ByeReason.Done).ConfigureAwait(false);
                return;
            }
        }

        if (!worker.TryAdopt(connection, outbound: false, out var replaced))
        {
            // G8: this side is the designated dialler and its own link is up: the other one goes.
            LogDuplicateClosed(_logger, peer);
            await ByeAndCloseAsync(connection, ByeReason.Done).ConfigureAwait(false);
            return;
        }

        if (replaced is not null)
        {
            await ByeAndCloseAsync(replaced, ByeReason.Done).ConfigureAwait(false);
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _stopping.Token);
        await RunLinkAsync(worker, connection, linked.Token).ConfigureAwait(false);
    }

    private static DialRole RoleOf(LocalDevice local, PeerDevice peer)
    {
        var weCanDial = peer.DialDirections.HasFlag(DialDirections.ThisToPeer);
        var theyCanDial = peer.DialDirections.HasFlag(DialDirections.PeerToThis);
        if (!weCanDial)
        {
            return DialRole.Never;
        }

        return !theyCanDial || local.Id < peer.Id ? DialRole.Designated : DialRole.ClassifyOnly;
    }

    private async Task DialLoopAsync(PeerWorker worker, CancellationToken stopping)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stopping, worker.Cancel.Token);
        var ct = linked.Token;
        var attempt = 0;
        var lastLinkEndUtc = _time.GetUtcNow();
        try
        {
            if (worker.Role == DialRole.ClassifyOnly)
            {
                await WaitAsync(s_classifyEvery, worker, ct).ConfigureAwait(false);
            }

            while (!ct.IsCancellationRequested)
            {
                if (worker.Link is { IsClosed: false } existing)
                {
                    await Task.WhenAny(existing.Completion, worker.WakeTask).ConfigureAwait(false);
                    if (existing.IsClosed)
                    {
                        attempt = 0;
                        lastLinkEndUtc = _time.GetUtcNow();
                        await WaitAsync(Delay(worker.Role, ref attempt), worker, ct).ConfigureAwait(false);
                    }

                    continue;
                }

                if (worker.Role == DialRole.ClassifyOnly && _time.GetUtcNow() - lastLinkEndUtc < s_classifyEvery)
                {
                    await WaitAsync(s_classifyEvery - (_time.GetUtcNow() - lastLinkEndUtc), worker, ct).ConfigureAwait(false);
                    continue;
                }

                var linkedUp = await DialOnceAsync(worker, ct).ConfigureAwait(false);
                if (linkedUp)
                {
                    // The link ran and dropped: the backoff starts again at 5 s.
                    attempt = 0;
                    lastLinkEndUtc = _time.GetUtcNow();
                }

                await WaitAsync(Delay(worker.Role, ref attempt), worker, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            LogLoopStopped(_logger, worker.PeerId);
        }
    }

    private static TimeSpan Delay(DialRole role, ref int attempt)
    {
        if (role == DialRole.ClassifyOnly)
        {
            return s_classifyEvery;
        }

        var delay = s_backoff[Math.Min(attempt, s_backoff.Length - 1)];
        attempt++;
        return delay;
    }

    private async Task WaitAsync(TimeSpan delay, PeerWorker worker, CancellationToken ct)
    {
        var wait = Task.Delay(delay, _time, ct);
        RedialScheduled?.Invoke(this, delay);
        await Task.WhenAny(wait, worker.WakeTask).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
    }

    /// <summary>One full peerLink dial; on success the link runs here until it closes. True when a link came up.</summary>
    private async Task<bool> DialOnceAsync(PeerWorker worker, CancellationToken ct)
    {
        var local = await _devices.GetLocalAsync(ct).ConfigureAwait(false);
        var peer = await _devices.FindPeerAsync(worker.PeerId, ct).ConfigureAwait(false);
        if (local is null || peer is null || peer.IsRevoked)
        {
            return false;
        }

        worker.Peer = peer;
        var outcome = await _dialer.DialAsync(PeerDialRequest.For(peer, local, ControlPurposes.PeerLink), ct).ConfigureAwait(false);
        var now = _time.GetUtcNow();
        if (outcome.Connection is not { } connection)
        {
            UpdateFacts(worker.PeerId, f => f with { LastDialFailure = outcome.Failure, LastDialFailureText = outcome.FailureText, LastDialUtc = now });
            return false;
        }

        UpdateFacts(worker.PeerId, f => f with { LastDialFailure = null, LastDialFailureText = null, LastDialUtc = now });
        if (!worker.TryAdopt(connection, outbound: true, out var replaced))
        {
            await ByeAndCloseAsync(connection, ByeReason.Done).ConfigureAwait(false);
            return true;
        }

        if (replaced is not null)
        {
            await ByeAndCloseAsync(replaced, ByeReason.Done).ConfigureAwait(false);
        }

        await RunLinkAsync(worker, connection, ct).ConfigureAwait(false);
        return true;
    }

    private async Task RunLinkAsync(PeerWorker worker, ControlConnection connection, CancellationToken ct)
    {
        var peerId = worker.PeerId;
        void OnPingReply(object? sender, EventArgs e) => UpdateFacts(peerId, f => f with { LastPingReplyUtc = _time.GetUtcNow() }, raise: false);
        connection.PingReplyReceived += OnPingReply;
        UpdateFacts(peerId, f => f with { Connected = true, LastFrameUtc = _time.GetUtcNow(), LastByeReason = null, ByeUtc = null });
        LogLinkUp(_logger, peerId, connection.IsServerSide);
        try
        {
            await StoreUtcOffsetAsync(worker, connection, ct).ConfigureAwait(false);
            await SendHelloFramesAsync(connection, peerId, ct).ConfigureAwait(false);
            while (await connection.ReceiveAsync(ct).ConfigureAwait(false) is { } envelope)
            {
                if (!await HandleFrameAsync(worker, connection, envelope, ct).ConfigureAwait(false))
                {
                    break;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException or OperationCanceledException)
        {
            var error = ex.GetType().Name;
            LogLinkEnded(_logger, peerId, error);
        }
        finally
        {
            connection.PingReplyReceived -= OnPingReply;
            worker.Release(connection);
            await connection.CloseAsync(CancellationToken.None).ConfigureAwait(false);
            UpdateFacts(peerId, f => f with { Connected = false, LastFrameUtc = connection.LastReceivedUtc ?? f.LastFrameUtc });
            worker.Wake();
        }
    }

    /// <summary>Keeps the peer's reported UTC offset (Hello / HelloAck) for Copy summary's local times (PRP 19).</summary>
    private async Task StoreUtcOffsetAsync(PeerWorker worker, ControlConnection connection, CancellationToken ct)
    {
        var offset = connection.RemoteHello?.UtcOffsetMinutes ?? connection.RemoteHelloAck?.UtcOffsetMinutes;
        if (offset is null)
        {
            return;
        }

        var peer = await _devices.FindPeerAsync(worker.PeerId, ct).ConfigureAwait(false);
        if (peer is null || peer.IsRevoked || peer.UtcOffsetMinutes == offset)
        {
            return;
        }

        var updated = peer with { UtcOffsetMinutes = offset };
        await _devices.UpsertPeerAsync(updated, ct).ConfigureAwait(false);
        worker.Peer = updated;
    }

    private async Task SendHelloFramesAsync(ControlConnection connection, DeviceId peer, CancellationToken ct)
    {
        await connection.SendAsync(MessageTypes.PeerStatus, await LocalStatusAsync(peer, ct).ConfigureAwait(false), null, ct).ConfigureAwait(false);
        var local = await _devices.GetLocalAsync(ct).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(local?.AdvertisedAddress))
        {
            await connection.SendAsync(MessageTypes.AddressAnnounce, new AddressAnnounceBody(local.AdvertisedAddress), null, ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// This device's PeerStatus for one peer: who holds the heavy lease (P-4), its clock status with its own SNTP check
    /// (PRP 12) and its own "Continuous monitoring" tick for the pair (PRP 14: either side can switch it off).
    /// </summary>
    private async Task<PeerStatusBody> LocalStatusAsync(DeviceId peer, CancellationToken ct)
    {
        var busy = _lease.Holder;
        var link = await _devices.GetLinkSettingsAsync(peer, ct).ConfigureAwait(false);
        return new PeerStatusBody(
            ClockStatusMapper.ToDto(_clock.Current),
            LocalHelloFactory.AppVersion,
            link.MonitoringEnabled,
            busy is null ? null : new BusyInfoDto(busy.UserName, busy.FromDevice, busy.UntilUtc));
    }

    /// <summary>The heavy lease was taken or released: every open link hears the new PeerStatus (the peer's Run test header).</summary>
    private void OnLeaseChanged(object? sender, EventArgs e) => _ = BroadcastStatusAsync();

    /// <summary>
    /// The clock status changed: every open link hears it, at most once per 10 s (PRP 12 step 15); a change inside that
    /// window is sent when it ends, carrying the status of that moment.
    /// </summary>
    private void OnClockChanged(object? sender, EventArgs e)
    {
        lock (_clockSendLock)
        {
            if (_clockSendTimer is not null)
            {
                return;
            }

            // Monotonic, not the wall clock: a backward step (the very change being sent) must not stretch the wait.
            var wait = _lastClockSendTimestamp is { } last
                ? NetworkTesterDefaults.PeerStatusMinInterval - _time.GetElapsedTime(last)
                : TimeSpan.Zero;
            if (wait <= TimeSpan.Zero)
            {
                _lastClockSendTimestamp = _time.GetTimestamp();
                _ = BroadcastStatusAsync();
                return;
            }

            _clockSendTimer = _time.CreateTimer(_ => SendDelayedClockStatus(), null, wait, Timeout.InfiniteTimeSpan);
        }
    }

    private void SendDelayedClockStatus()
    {
        lock (_clockSendLock)
        {
            _clockSendTimer?.Dispose();
            _clockSendTimer = null;
            _lastClockSendTimestamp = _time.GetTimestamp();
        }

        _ = BroadcastStatusAsync();
    }

    private async Task BroadcastStatusAsync()
    {
        try
        {
            foreach (var peer in _workers.Keys)
            {
                var status = await LocalStatusAsync(peer, CancellationToken.None).ConfigureAwait(false);
                await TrySendAsync(peer, MessageTypes.PeerStatus, status, CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            // A link closing mid-write; the next lease change or link-up sends the status again.
            var error = ex.GetType().Name;
            LogStatusNotSent(_logger, error, ex);
        }
    }

    /// <summary>False when the link is over (Bye).</summary>
    private async Task<bool> HandleFrameAsync(PeerWorker worker, ControlConnection connection, Envelope envelope, CancellationToken ct)
    {
        var peerId = worker.PeerId;
        if (_waiters.TryRemove((peerId, envelope.Type), out var waiter))
        {
            waiter.TrySetResult(envelope);
            return true;
        }

        switch (envelope.Type)
        {
            case MessageTypes.AddressAnnounce:
                await OnAddressAnnounceAsync(peerId, MessageSerializer.Unwrap<AddressAnnounceBody>(envelope).Address, ct).ConfigureAwait(false);
                return true;
            case MessageTypes.PeerStatus:
                var status = MessageSerializer.Unwrap<PeerStatusBody>(envelope);
                var peerName = worker.Peer?.Name ?? peerId.ToString();
                _clock.ReportPeerOwnCheck(peerId, peerName, ClockStatusMapper.OwnCheckOf(status.Clock, peerName));
                UpdateFacts(peerId, f => f with { LastPeerStatus = status });
                break;
            case MessageTypes.Bye:
                var bye = MessageSerializer.Unwrap<ByeBody>(envelope);
                if (bye.Reason == ByeReason.AppClosing)
                {
                    await OnAppClosedAsync(worker, ct).ConfigureAwait(false);
                }

                return false;
            case MessageTypes.Error:
                var error = MessageSerializer.Unwrap<ErrorBody>(envelope);
                LogPeerError(_logger, peerId, error.Code);
                return true;
        }

        if (_handlers.TryGetValue(envelope.Type, out var handler))
        {
            await handler.HandleAsync(peerId, connection, envelope, ct).ConfigureAwait(false);
        }

        return true;
    }

    private async Task OnAppClosedAsync(PeerWorker worker, CancellationToken ct)
    {
        var now = _time.GetUtcNow();
        UpdateFacts(worker.PeerId, f => f with { LastByeReason = PeerLinkFacts.AppClosing, ByeUtc = now, Connected = false });
        var peer = await _devices.FindPeerAsync(worker.PeerId, ct).ConfigureAwait(false) ?? worker.Peer;
        if (peer is not null)
        {
            await _activity.AppendAsync(PeerActivityText.AppClosed(peer, now), ct).ConfigureAwait(false);
        }
    }

    private async Task OnAddressAnnounceAsync(DeviceId peerId, string address, CancellationToken ct)
    {
        var trimmed = address.Trim();
        if (!PeerAddress.TryParse(trimmed, NetworkTesterDefaults.ControlPort, out _))
        {
            LogBadAddress(_logger, peerId);
            return;
        }

        var peer = await _devices.FindPeerAsync(peerId, ct).ConfigureAwait(false);
        if (peer is null || peer.IsRevoked || string.Equals(peer.AdvertisedAddress, trimmed, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var now = _time.GetUtcNow();
        var updated = peer with { PreviousAddress = peer.AdvertisedAddress, AdvertisedAddress = trimmed, AddressChangedUtc = now };
        await _devices.UpsertPeerAsync(updated, ct).ConfigureAwait(false);
        if (_workers.TryGetValue(peerId, out var worker))
        {
            worker.Peer = updated;
        }

        await _activity.AppendAsync(PeerActivityText.AddressChanged(updated, peer.AdvertisedAddress, trimmed, now), ct).ConfigureAwait(false);
        FactsChanged?.Invoke(this, new PeerLinkFactsChangedEventArgs(FactsOf(peerId)));
    }

    private void UpdateFacts(DeviceId peer, Func<PeerLinkFacts, PeerLinkFacts> change, bool raise = true)
    {
        var updated = _facts.AddOrUpdate(peer, id => change(PeerLinkFacts.None(id)), (_, current) => change(current));
        if (raise)
        {
            FactsChanged?.Invoke(this, new PeerLinkFactsChangedEventArgs(updated));
        }
    }

    private async Task ReconcileQuietlyAsync()
    {
        try
        {
            await ReconcileAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Engine cannot name the store's exception types; the next pass tries again.
            var error = ex.GetType().Name;
            LogReconcileFailed(_logger, error, ex);
        }
    }

    private async Task ByeAndCloseAsync(ControlConnection link, ByeReason reason)
    {
        try
        {
            using var timeout = new CancellationTokenSource(NetworkTesterDefaults.StopWithin);
            await link.SendAsync(MessageTypes.Bye, new ByeBody(reason), null, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException)
        {
            LogByeNotSent(_logger, link.RemoteEndPoint);
        }

        await link.CloseAsync(CancellationToken.None).ConfigureAwait(false);
    }

    [LoggerMessage(EventId = 8089, Level = LogLevel.Debug, Message = "PeerStatus could not be sent after a heavy lease change: {Error}")]
    private static partial void LogStatusNotSent(ILogger logger, string error, Exception exception);

    [LoggerMessage(EventId = 8080, Level = LogLevel.Information, Message = "Peer link to {Peer} is up (inbound {Inbound})")]
    private static partial void LogLinkUp(ILogger logger, DeviceId peer, bool inbound);

    [LoggerMessage(EventId = 8081, Level = LogLevel.Information, Message = "Peer link to {Peer} ended ({Reason})")]
    private static partial void LogLinkEnded(ILogger logger, DeviceId peer, string reason);

    [LoggerMessage(EventId = 8082, Level = LogLevel.Debug, Message = "Peer link to {Peer}: a second link was closed (the designated dialler's is kept)")]
    private static partial void LogDuplicateClosed(ILogger logger, DeviceId peer);

    [LoggerMessage(EventId = 8083, Level = LogLevel.Debug, Message = "Peer link dial loop for {Peer} stopped")]
    private static partial void LogLoopStopped(ILogger logger, DeviceId peer);

    [LoggerMessage(EventId = 8084, Level = LogLevel.Information, Message = "Peer {Peer} sent Error {Code} on the peer link")]
    private static partial void LogPeerError(ILogger logger, DeviceId peer, string code);

    [LoggerMessage(EventId = 8085, Level = LogLevel.Warning, Message = "Peer {Peer} announced an address that does not parse; ignored")]
    private static partial void LogBadAddress(ILogger logger, DeviceId peer);

    [LoggerMessage(EventId = 8086, Level = LogLevel.Warning, Message = "Could not refresh the peer list: {Error}")]
    private static partial void LogReconcileFailed(ILogger logger, string error, Exception exception);

    [LoggerMessage(EventId = 8087, Level = LogLevel.Debug, Message = "Bye could not be sent to {Remote}")]
    private static partial void LogByeNotSent(ILogger logger, System.Net.IPEndPoint remote);

    private enum DialRole
    {
        Never,
        ClassifyOnly,
        Designated,
    }

    private sealed class PeerWorker(DeviceId peerId)
    {
        private readonly Lock _lock = new();
        private TaskCompletionSource _wake = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private ControlConnection? _link;
        private bool _linkIsOutbound;

        public DeviceId PeerId { get; } = peerId;

        public PeerDevice? Peer { get; set; }

        public DialRole Role { get; set; }

        public Task? Loop { get; set; }

        public CancellationTokenSource Cancel { get; } = new();

        public ControlConnection? Link
        {
            get
            {
                lock (_lock)
                {
                    return _link;
                }
            }
        }

        public Task WakeTask
        {
            get
            {
                lock (_lock)
                {
                    return _wake.Task;
                }
            }
        }

        public void Wake()
        {
            TaskCompletionSource previous;
            lock (_lock)
            {
                previous = _wake;
                _wake = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            previous.TrySetResult();
        }

        /// <summary>
        /// G8: a new link replaces an open one only when it is the designated dialler's (ours when outbound and we are
        /// designated, theirs when inbound and we are not); otherwise the new one is refused.
        /// </summary>
        public bool TryAdopt(ControlConnection connection, bool outbound, out ControlConnection? replaced)
        {
            lock (_lock)
            {
                replaced = null;
                if (_link is { IsClosed: false } existing)
                {
                    var newIsDesignated = outbound == (Role == DialRole.Designated);
                    var existingIsDesignated = _linkIsOutbound == (Role == DialRole.Designated);
                    if (!newIsDesignated || existingIsDesignated)
                    {
                        return false;
                    }

                    replaced = existing;
                }

                _link = connection;
                _linkIsOutbound = outbound;
                return true;
            }
        }

        public void Release(ControlConnection connection)
        {
            lock (_lock)
            {
                if (ReferenceEquals(_link, connection))
                {
                    _link = null;
                }
            }
        }
    }
}
