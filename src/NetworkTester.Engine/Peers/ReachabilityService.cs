using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetworkTester.Domain;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Sessions;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Serialization;

namespace NetworkTester.Engine.Peers;

/// <summary>
/// "Reachable" from the most recent real inbound contacts (an authenticated control connection from a paired peer, the
/// first packet of an armed session on a data port), kept in memory since the app started (§ 8 Q4); "Check reachability"
/// sends <c>ReachabilityRequest</c> on the link of a peer that can dial this device and waits at most 20 s for its
/// <c>ReachabilityReport</c> (protocol.md P-4.1). One check at a time.
/// </summary>
public sealed partial class ReachabilityService : IReachabilityService, IEngineComponent
{
    internal static readonly TimeSpan CheckTimeout = NetworkTesterDefaults.ReachabilityCheckTimeout;

    private const string UnknownPeerName = "A paired device";

    private readonly PeerLinkManager _links;
    private readonly IPeerDirectory _directory;
    private readonly IOptionsMonitor<EngineOptions> _options;
    private readonly TimeProvider _time;
    private readonly ILogger<ReachabilityService> _logger;
    private readonly Lock _lock = new();
    private Contact? _control;
    private Contact? _data;
    private CheckResult? _lastCheck;
    private int _checking;

    internal ReachabilityService(
        ControlListener listener,
        SessionTable sessions,
        PeerLinkManager links,
        IPeerDirectory directory,
        IOptionsMonitor<EngineOptions> options,
        TimeProvider time,
        ILogger<ReachabilityService> logger)
    {
        ArgumentNullException.ThrowIfNull(listener);
        ArgumentNullException.ThrowIfNull(sessions);
        _links = links;
        _directory = directory;
        _options = options;
        _time = time;
        _logger = logger;
        listener.AuthenticatedConnectionAccepted += (_, e) => OnControlContact(e);
        sessions.InboundContact += (_, e) => OnDataContact(e);
        directory.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? Changed;

    /// <summary>
    /// After the peer links (300): an engine component only so that it exists, subscribed to the contacts, from the
    /// engine's start; it has nothing to start or stop.
    /// </summary>
    int IEngineComponent.Order => 320;

    public ReachabilityInfo Current
    {
        get
        {
            Contact? control;
            Contact? data;
            CheckResult? check;
            lock (_lock)
            {
                (control, data, check) = (_control, _data, _lastCheck);
            }

            var options = _options.CurrentValue;
            var zone = _time.LocalTimeZone;
            var (level, text, last) = (control, data) switch
            {
                (_, { } d) => (Level.Green, ReachabilityText.Yes(NameOf(d), control?.Port ?? options.ControlPort, d.Port, Later(control, d).AtUtc, zone), Later(control, d).AtUtc),
                ({ } c, null) => (Level.Amber, ReachabilityText.Partly(NameOf(c), c.Port, options.DataPort, c.AtUtc, zone), c.AtUtc),
                _ => (Level.Amber, ReachabilityText.NotYet, (DateTimeOffset?)null),
            };
            var canCheck = DialablePeer() is not null;
            return new ReachabilityInfo(level, text, check?.Text, last, canCheck, canCheck ? null : ReachabilityText.NoDialablePeer)
            {
                CheckLevel = check?.Level ?? Level.Green,
                IsChecking = Volatile.Read(ref _checking) != 0,
            };
        }
    }

    public async Task<ReachabilityInfo> CheckAsync(CancellationToken ct)
    {
        if (DialablePeer() is not { } peer || Interlocked.Exchange(ref _checking, 1) != 0)
        {
            return Current;
        }

        try
        {
            Changed?.Invoke(this, EventArgs.Empty);
            var options = _options.CurrentValue;
            var request = new ReachabilityRequestBody(options.ControlPort, options.DataPort);
            var reply = await _links.RequestAsync(peer.Id, MessageTypes.ReachabilityRequest, request, MessageTypes.ReachabilityReport, CheckTimeout, ct)
                .ConfigureAwait(false);
            var result = Judge(peer.Name, options, Read(reply));
            lock (_lock)
            {
                _lastCheck = result;
            }

            LogChecked(_logger, peer.Id, result.Level);
        }
        finally
        {
            Volatile.Write(ref _checking, 0);
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return Current;
    }

    Task IEngineComponent.StartAsync(CancellationToken ct) => Task.CompletedTask;

    Task IEngineComponent.StopAsync(EngineStopReason reason, CancellationToken ct) => Task.CompletedTask;

    /// <summary>What the report says, worded (§ 5): no report → "did not answer", the control port first, then the data port.</summary>
    internal static CheckResult Judge(string peerName, EngineOptions options, ReachabilityReportBody? report)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (report is null)
        {
            return new CheckResult(Level.Red, ReachabilityText.NoAnswer(peerName));
        }

        if (!ReachabilityText.IsReached(report.Control))
        {
            return new CheckResult(Level.Red, ReachabilityText.ControlBlocked(peerName, options.ControlPort));
        }

        var tcp = ReachabilityText.IsReached(report.DataTcp);
        var udp = ReachabilityText.IsReached(report.DataUdp);
        return tcp && udp
            ? new CheckResult(Level.Green, ReachabilityText.AllOk(peerName, options.ControlPort, options.DataPort))
            : new CheckResult(Level.Amber, ReachabilityText.DataBlocked(peerName, options.ControlPort, options.DataPort, tcp, udp));
    }

    private static Contact Later(Contact? a, Contact b) => a is not null && a.AtUtc > b.AtUtc ? a : b;

    private ReachabilityReportBody? Read(Protocol.Framing.Envelope? reply)
    {
        if (reply is null)
        {
            return null;
        }

        try
        {
            return MessageSerializer.Unwrap<ReachabilityReportBody>(reply);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            LogBadReport(_logger, ex);
            return null;
        }
    }

    /// <summary>A paired peer that can dial this device and whose link is up now.</summary>
    private PeerDevice? DialablePeer() => _directory.Peers
        .Select(view => view.Peer)
        .FirstOrDefault(peer => !peer.IsRevoked && peer.DialDirections.HasFlag(DialDirections.PeerToThis) && _links.IsConnected(peer.Id));

    private string NameOf(Contact contact) =>
        _directory.Peers.FirstOrDefault(view => view.Peer.Id == contact.Peer)?.Peer.Name ?? contact.Name ?? UnknownPeerName;

    private void OnControlContact(AuthenticatedConnectionEventArgs e)
    {
        lock (_lock)
        {
            _control = new Contact(e.Peer, null, e.LocalPort, e.AtUtc);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnDataContact(InboundContactEventArgs e)
    {
        lock (_lock)
        {
            _data = new Contact(e.Peer, e.PeerName, e.LocalPort, e.AtUtc);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    [LoggerMessage(EventId = 20010, Level = LogLevel.Information, Message = "Check reachability through {Peer}: {Level}")]
    private static partial void LogChecked(ILogger logger, DeviceId peer, Level level);

    [LoggerMessage(EventId = 20011, Level = LogLevel.Warning, Message = "A ReachabilityReport could not be read")]
    private static partial void LogBadReport(ILogger logger, Exception exception);

    internal sealed record CheckResult(Level Level, string Text);

    private sealed record Contact(DeviceId Peer, string? Name, int Port, DateTimeOffset AtUtc);
}
