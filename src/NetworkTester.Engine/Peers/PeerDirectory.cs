using Microsoft.Extensions.Logging;
using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Clock;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Monitoring;
using NetworkTester.Engine.Pairing;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Security;
using NetworkTester.Engine.Sessions;

namespace NetworkTester.Engine.Peers;

/// <summary>
/// The Devices table: the stored peers with the status the peer links and monitoring give them
/// (<see cref="ReachabilityRules"/>, <see cref="LiveLinkBoard"/>), read from the stores when the link facts change and
/// every 10 s, and re-evaluated every second without a store read so a threshold crossing (Degraded at 60 s,
/// Unreachable at 2 min, a stale live value) raises <see cref="Changed"/> within 1 s with no new frame (PRP 14 G12).
/// Revoke kills the peer's connections, runs and sessions at once, deny-lists its identity and writes the Revoked row.
/// </summary>
public sealed partial class PeerDirectory : IPeerDirectory, IEngineComponent, IDisposable
{
    private static readonly TimeSpan s_refreshEvery = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan s_reevaluateEvery = TimeSpan.FromSeconds(1);

    private readonly IDeviceStore _devices;
    private readonly PeerLinkManager _links;
    private readonly PinnedCertificateValidator _pins;
    private readonly ConnectionRegistry _connections;
    private readonly ResponderSessionHost _responder;
    private readonly IActivityLog _activity;
    private readonly IClockCheckService _clock;
    private readonly LiveLinkBoard _board;
    private readonly TimeProvider _time;
    private readonly ILogger<PeerDirectory> _logger;
    private readonly SemaphoreSlim _refresh = new(1, 1);
    private IReadOnlyList<PeerView> _peers = [];
    private ITimer? _timer;
    private ITimer? _reevaluateTimer;
    private DateTimeOffset? _engineStartUtc;

    internal PeerDirectory(
        IDeviceStore devices,
        PeerLinkManager links,
        PinnedCertificateValidator pins,
        ConnectionRegistry connections,
        ResponderSessionHost responder,
        IActivityLog activity,
        IClockCheckService clock,
        LiveLinkBoard board,
        TimeProvider time,
        ILogger<PeerDirectory> logger)
    {
        _devices = devices;
        _links = links;
        _pins = pins;
        _connections = connections;
        _responder = responder;
        _activity = activity;
        _clock = clock;
        _board = board;
        _time = time;
        _logger = logger;
        _links.FactsChanged += (_, _) => _ = RefreshQuietlyAsync();

        // The cross-check can turn a peer's Clock cell Red without any frame from it (PRP 12 contract gap 6).
        _clock.Changed += (_, _) => _ = RefreshQuietlyAsync();

        // A new live summary, or monitoring of a pair starting or stopping (PRP 14).
        _board.Changed += (_, _) => Reevaluate();
    }

    public event EventHandler? Changed;

    /// <summary>A peer was revoked: the run coordinator ends its runs with it (wired in <c>AddNetworkTesterEngine</c>).</summary>
    internal event EventHandler<DeviceId>? PeerRevoked;

    public IReadOnlyList<PeerView> Peers => Volatile.Read(ref _peers);

    public int Order => 310;

    public async Task StartAsync(CancellationToken ct)
    {
        _engineStartUtc ??= _time.GetUtcNow();
        await RefreshAsync(ct).ConfigureAwait(false);
        _timer ??= _time.CreateTimer(_ => _ = RefreshQuietlyAsync(), null, s_refreshEvery, s_refreshEvery);
        _reevaluateTimer ??= _time.CreateTimer(_ => Reevaluate(), null, s_reevaluateEvery, s_reevaluateEvery);
    }

    public Task StopAsync(EngineStopReason reason, CancellationToken ct)
    {
        _timer?.Dispose();
        _timer = null;
        _reevaluateTimer?.Dispose();
        _reevaluateTimer = null;
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _reevaluateTimer?.Dispose();
        _refresh.Dispose();
    }

    /// <summary>Saved, then the peer hears this side's monitoring tick in a new PeerStatus (PRP 14: either side can untick it).</summary>
    public async Task SaveLinkSettingsAsync(LinkSettings settings, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(settings);
        await _devices.SaveLinkSettingsAsync(settings, ct).ConfigureAwait(false);
        await RefreshAsync(ct).ConfigureAwait(false);
        await _links.SendStatusAsync(settings.PeerId, ct).ConfigureAwait(false);
    }

    public async Task UpdateAddressAsync(DeviceId peerId, string address, CancellationToken ct)
    {
        if (!PeerAddress.TryParse(address, NetworkTesterDefaults.ControlPort, out _))
        {
            throw new ArgumentException("The address is not a host name or IP address.", nameof(address));
        }

        var peer = await _devices.FindPeerAsync(peerId, ct).ConfigureAwait(false) ?? throw new KeyNotFoundException($"No paired device {peerId}.");
        await _devices.UpsertPeerAsync(peer with { AdvertisedAddress = address.Trim() }, ct).ConfigureAwait(false);
        await _links.ReconcileAsync(ct).ConfigureAwait(false);
        await RefreshAsync(ct).ConfigureAwait(false);
    }

    public async Task RevokeAsync(DeviceId peerId, string revokedBy, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(revokedBy);
        var peer = await _devices.FindPeerAsync(peerId, ct).ConfigureAwait(false) ?? throw new KeyNotFoundException($"No paired device {peerId}.");
        var now = _time.GetUtcNow();
        await _devices.RevokeAsync(peerId, now, ct).ConfigureAwait(false);
        if (!peer.Fingerprint.IsEmpty)
        {
            _pins.Unpin(peer.Fingerprint, deny: true);
        }

        // At once (FEATURES 2.1): runs, sessions, the peer link and every other open connection of that identity.
        PeerRevoked?.Invoke(this, peerId);
        _responder.EndSessionsOf(peerId);
        await _links.RemoveAsync(peerId).ConfigureAwait(false);
        foreach (var connection in _connections.ByFingerprint(peer.Fingerprint))
        {
            await connection.CloseAsync(CancellationToken.None).ConfigureAwait(false);
        }

        await _activity.AppendAsync(PairingActivity.Revoked(peer.Name, peerId, revokedBy, now), ct).ConfigureAwait(false);
        LogRevoked(_logger, peer.Name);
        await RefreshAsync(ct).ConfigureAwait(false);
    }

    internal async Task RefreshAsync(CancellationToken ct)
    {
        await _refresh.WaitAsync(ct).ConfigureAwait(false);
        bool changed;
        try
        {
            var now = _time.GetUtcNow();
            var peers = await _devices.ListPeersAsync(includeRevoked: true, ct).ConfigureAwait(false);
            var views = new List<PeerView>(peers.Count);
            foreach (var peer in peers)
            {
                var link = await _devices.GetLinkSettingsAsync(peer.Id, ct).ConfigureAwait(false);
                views.Add(new PeerView(peer, link, StatusOf(peer, _links.FactsOf(peer.Id), now)));
            }

            IReadOnlyList<PeerView> ordered =
            [
                .. views.Where(v => !v.Peer.IsRevoked).OrderBy(v => v.Peer.Name, StringComparer.CurrentCultureIgnoreCase),
                .. views.Where(v => v.Peer.IsRevoked).OrderByDescending(v => v.Peer.RevokedUtc),
            ];
            changed = !ordered.SequenceEqual(_peers);
            Volatile.Write(ref _peers, ordered);
        }
        finally
        {
            _refresh.Release();
        }

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// G12: every second, the cached rows' statuses again (no store read); <see cref="Changed"/> only when a row's
    /// reachability, Run test reason or live staleness changed (ages are formatted by the view from LastHeardUtc).
    /// </summary>
    internal void Reevaluate()
    {
        try
        {
            if (!_refresh.Wait(0))
            {
                // A store refresh is under way and computes the same statuses.
                return;
            }
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        bool changed;
        try
        {
            var now = _time.GetUtcNow();
            var before = _peers;
            IReadOnlyList<PeerView> after = [.. before.Select(view => view with { Status = StatusOf(view.Peer, _links.FactsOf(view.Peer.Id), now) })];
            changed = before.Zip(after).Any(pair => !SameShown(pair.First.Status, pair.Second.Status));
            Volatile.Write(ref _peers, after);
        }
        finally
        {
            _refresh.Release();
        }

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private static bool SameShown(PeerStatus a, PeerStatus b) =>
        a.Reachability == b.Reachability
        && string.Equals(a.RunTestDisabledReason, b.RunTestDisabledReason, StringComparison.Ordinal)
        && a.Live?.IsStale == b.Live?.IsStale
        && Equals(a.Live?.AsOfUtc, b.Live?.AsOfUtc);

    private PeerStatus StatusOf(PeerDevice peer, PeerLinkFacts facts, DateTimeOffset now)
    {
        var echo = _board.EchoOf(peer.Id);
        var reachability = ReachabilityRules.Evaluate(peer, facts, now, _engineStartUtc, echo);
        var lastHeard = ReachabilityRules.LastHeard(facts, echo);
        var busy = facts.LastPeerStatus?.Busy is { } b && b.UntilUtc > now ? new BusyInfo(b.UserName, b.FromDevice, b.UntilUtc) : null;
        var reported = ClockStatusMapper.FromDto(facts.LastPeerStatus?.Clock, peer.Name);
        var live = _board.LiveOf(peer.Id) is { } summary ? summary with { IsStale = LiveSummaryCalculator.IsStale(summary.AsOfUtc, now) } : null;
        var silentFor = now - (lastHeard ?? _engineStartUtc ?? now);
        return new PeerStatus(
            reachability,
            lastHeard,
            _clock.StatusForPeer(peer.Id, reported),
            busy,
            live,
            RunTestDisabledText.For(peer, reachability, facts, silentFor, now, _time.LocalTimeZone));
    }

    private async Task RefreshQuietlyAsync()
    {
        try
        {
            await RefreshAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not ObjectDisposedException)
        {
            // Engine cannot name the store's exception types; the next refresh tries again.
            var error = ex.GetType().Name;
            LogRefreshFailed(_logger, error, ex);
        }
        catch (ObjectDisposedException)
        {
            // The engine is shutting down: there is no table left to refresh.
        }
    }

    [LoggerMessage(EventId = 8090, Level = LogLevel.Information, Message = "Revoked {Peer}: its connections and sessions were closed")]
    private static partial void LogRevoked(ILogger logger, string peer);

    [LoggerMessage(EventId = 8091, Level = LogLevel.Warning, Message = "Could not refresh the Devices list: {Error}")]
    private static partial void LogRefreshFailed(ILogger logger, string error, Exception exception);
}
