using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Limits;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Runners.TcpConnect;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Security;
using NetworkTester.Engine.Sessions;

namespace NetworkTester.Engine.Hosting;

/// <summary>
/// The engine inside the app (FEATURES 2.8 Processes): settings → identity → orphan runs → the Responder (control
/// listener, then the UDP and TCP data ports, PRP 09) → the components in order. A Responder that cannot bind (either
/// port) is reported with a suggested port and does NOT stop the engine (peer links still dial out). The app close stops everything within 1 s: every run saved and told
/// <c>Stop{appClosing}</c>, every peer link told <c>Bye{appClosing}</c>.
/// </summary>
public sealed partial class EngineHost : IEngineHost, IHostedService, IDisposable
{
    private static readonly TimeSpan s_appCloseCap = TimeSpan.FromMilliseconds(700);

    private readonly EngineSettingsCache _settings;
    private readonly IAppPaths _paths;
    private readonly IdentityProvider _identity;
    private readonly PinnedCertificateValidator _pins;
    private readonly OrphanRunRecovery _orphans;
    private readonly HeavyTestCounter _heavyTests;
    private readonly IRunStore _runs;
    private readonly IDeviceStore _devices;
    private readonly ControlListener _listener;
    private readonly PortAvailability _ports;
    private readonly IReadOnlyList<IEngineComponent> _components;
    private readonly RunCoordinator _coordinator;
    private readonly ResponderSessionHost _responder;
    private readonly RunRegistry _registry;
    private readonly Peers.PeerLinkManager _links;
    private readonly UdpDataPort _udp;
    private readonly TcpDataPort _tcp;
    private readonly ILocalSystemInfo _system;
    private readonly TimeProvider _time;
    private readonly ILogger<EngineHost> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private ResponderStatus _status = ResponderStatus.NotStarted;
    private EngineOptions? _bound;
    private bool _started;
    private bool _rebindPending;

    internal EngineHost(
        EngineSettingsCache settings,
        IAppPaths paths,
        IdentityProvider identity,
        PinnedCertificateValidator pins,
        OrphanRunRecovery orphans,
        HeavyTestCounter heavyTests,
        IRunStore runs,
        IDeviceStore devices,
        ControlListener listener,
        PortAvailability ports,
        IEnumerable<IEngineComponent> components,
        RunCoordinator coordinator,
        ResponderSessionHost responder,
        RunRegistry registry,
        Peers.PeerLinkManager links,
        UdpDataPort udp,
        TcpDataPort tcp,
        ILocalSystemInfo system,
        TimeProvider time,
        ILogger<EngineHost> logger)
    {
        _settings = settings;
        _paths = paths;
        _identity = identity;
        _pins = pins;
        _orphans = orphans;
        _heavyTests = heavyTests;
        _runs = runs;
        _devices = devices;
        _listener = listener;
        _ports = ports;
        _components = [.. components.OrderBy(c => c.Order)];
        _coordinator = coordinator;
        _responder = responder;
        _registry = registry;
        _links = links;
        _udp = udp;
        _tcp = tcp;
        _system = system;
        _time = time;
        _logger = logger;
        _registry.BecameIdle += (_, _) => _ = RebindIfPendingAsync();
    }

    public event EventHandler? ResponderStatusChanged;

    public ResponderStatus Responder => Volatile.Read(ref _status);

    async Task IHostedService.StartAsync(CancellationToken cancellationToken) => await StartAsync(cancellationToken).ConfigureAwait(false);

    async Task IHostedService.StopAsync(CancellationToken cancellationToken) =>
        await StopAsync(EngineStopReason.AppClosing, cancellationToken).ConfigureAwait(false);

    public async Task StartAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_started)
            {
                return;
            }

            var options = await _settings.LoadAsync(ct).ConfigureAwait(false);
            _paths.EnsureDataDirectory();
            await _identity.LoadOrCreateAsync(ct).ConfigureAwait(false);
            await ApplyLocalDeviceAsync(options, ct).ConfigureAwait(false);
            await _pins.ReloadAsync(ct).ConfigureAwait(false);

            // Before the listener: no new run can race the recovery.
            await _orphans.RecoverAsync(ct).ConfigureAwait(false);
            await SeedHeavyTestsAsync(ct).ConfigureAwait(false);
            Bind(options);
            foreach (var component in _components)
            {
                await component.StartAsync(ct).ConfigureAwait(false);
            }

            _started = true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task StopAsync(EngineStopReason reason, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!_started)
            {
                return;
            }

            _started = false;

            // G7: runs (both roles) are saved and told Stop{appClosing} within the 700 ms cap, the peer links say Bye at
            // the same time; then the listener closes what is left.
            using var cap = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cap.CancelAfter(s_appCloseCap);
            var runs = Task.WhenAll(_coordinator.StopAllAsync(cap.Token), _responder.StopAllAsync(cap.Token));
            var components = StopComponentsAsync(reason, ct);
            await Task.WhenAll(IgnoreCancellation(runs), components).ConfigureAwait(false);
            await StopDataPortsAsync().ConfigureAwait(false);
            await _listener.StopAsync().ConfigureAwait(false);
            SetStatus(ResponderStatus.NotStarted);
            LogStopped(_logger);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    public async Task ApplySettingsAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var before = _settings.Current;
            var after = await _settings.LoadAsync(ct).ConfigureAwait(false);
            var local = await ApplyLocalDeviceAsync(after, ct).ConfigureAwait(false);
            if (!_started)
            {
                return;
            }

            if (BindingChanged(_bound, after))
            {
                if (_registry.IsIdle)
                {
                    await RebindAsync(after).ConfigureAwait(false);
                }
                else
                {
                    // §8 Q7: a run in progress keeps its port; the listener moves when the last run ends.
                    _rebindPending = true;
                    LogRebindDeferred(_logger);
                }
            }

            if (!string.Equals(before.AdvertisedAddress, after.AdvertisedAddress, StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(local.AdvertisedAddress))
            {
                await _links.AnnounceAddressAsync(local.AdvertisedAddress, ct).ConfigureAwait(false);
            }

            if (!string.Equals(before.DeviceName, after.DeviceName, StringComparison.Ordinal))
            {
                await _links.RecycleAsync(ct).ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private static bool BindingChanged(EngineOptions? bound, EngineOptions next) =>
        bound is null || bound.ControlPort != next.ControlPort || bound.DataPort != next.DataPort
        || !string.Equals(bound.InterfaceAddress, next.InterfaceAddress, StringComparison.Ordinal);

    private static async Task IgnoreCancellation(Task task)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The 700 ms cap ran out: what was not saved is ended by orphan recovery at the next start.
        }
    }

    private async Task StopComponentsAsync(EngineStopReason reason, CancellationToken ct)
    {
        foreach (var component in _components.Reverse())
        {
            await component.StopAsync(reason, ct).ConfigureAwait(false);
        }
    }

    private async Task RebindIfPendingAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_rebindPending && _started && _registry.IsIdle)
            {
                await RebindAsync(_settings.Current).ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task RebindAsync(EngineOptions options)
    {
        _rebindPending = false;
        await StopDataPortsAsync().ConfigureAwait(false);
        await _listener.StopAsync().ConfigureAwait(false);
        Bind(options);
    }

    /// <summary>
    /// The Responder: the control listener, then the UDP and TCP data ports (PRP 09), or why not with a port that would
    /// work (G1, G3) — a data port that cannot bind is reported exactly like the control port. Never throws.
    /// </summary>
    private void Bind(EngineOptions options)
    {
        _bound = options;
        var address = options.InterfaceAddress is { } text && IPAddress.TryParse(text, out var parsed) ? parsed : IPAddress.Any;
        try
        {
            _listener.Start(new IPEndPoint(address, options.ControlPort));
        }
        catch (SocketException ex)
        {
            Fail(address, options.ControlPort, options.DataPort, ex.SocketErrorCode, udp: false);
            return;
        }

        var udp = true;
        try
        {
            _udp.Start();
            udp = false;
            _tcp.Start();
        }
        catch (SocketException ex)
        {
            _ = StopDataPortsAsync().AsTask();
            Fail(address, options.DataPort, options.ControlPort, ex.SocketErrorCode, udp);
            return;
        }

        var endpoint = _listener.LocalEndPoint!;
        SetStatus(ResponderStatus.Listening(endpoint, _time.GetUtcNow()));
        LogListening(_logger, endpoint, options.DataPort);
    }

    private void Fail(IPAddress address, int port, int otherPort, SocketError error, bool udp)
    {
        var check = _ports.Classify(error, port, udp);
        var failure = check switch
        {
            PortCheck.ExcludedRange => ResponderFailure.ExcludedRange,
            PortCheck.AddressUnavailable => ResponderFailure.AddressUnavailable,
            _ => ResponderFailure.PortInUse,
        };
        var suggested = failure == ResponderFailure.AddressUnavailable
            ? null
            : _ports.SuggestFree(address, port, alsoUdp: true, new HashSet<int> { otherPort });
        SetStatus(ResponderStatus.Failed(failure, port, suggested));
        LogNotListening(_logger, port, failure, suggested);
    }

    private async ValueTask StopDataPortsAsync()
    {
        await _udp.StopAsync().ConfigureAwait(false);
        await _tcp.StopAsync().ConfigureAwait(false);
    }

    /// <summary>The local device row follows the settings, so Hello / HelloAck carry the name, address and ports.</summary>
    private async Task<LocalDevice> ApplyLocalDeviceAsync(EngineOptions options, CancellationToken ct)
    {
        var local = await _devices.GetLocalAsync(ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The local device row is missing: load the identity first.");
        var updated = local with
        {
            Name = options.DeviceName ?? _system.Hostname,
            AdvertisedAddress = options.AdvertisedAddress ?? local.AdvertisedAddress,
            InterfaceAddress = options.InterfaceAddress,
            ControlPort = options.ControlPort,
            DataPort = options.DataPort,
        };
        if (updated != local)
        {
            await _devices.SaveLocalAsync(updated, ct).ConfigureAwait(false);
        }

        return updated;
    }

    /// <summary>G15: heavy tests this device served in the last hour survive a restart.</summary>
    private async Task SeedHeavyTestsAsync(CancellationToken ct)
    {
        var now = _time.GetUtcNow();
        var served = new List<(Domain.Runs.RunId, DateTimeOffset)>();
        foreach (var peer in await _devices.ListPeersAsync(includeRevoked: true, ct).ConfigureAwait(false))
        {
            var link = await _devices.GetLinkSettingsAsync(peer.Id, ct).ConfigureAwait(false);
            foreach (var item in await _runs.ListForPeerAsync(peer.Id, now - TimeSpan.FromHours(1), now + TimeSpan.FromMinutes(1), ct).ConfigureAwait(false))
            {
                if (await _runs.GetAsync(item.RunId, ct).ConfigureAwait(false) is { IsInitiator: false } run
                    && run.Granted.Any(spec => LimitPolicy.IsHeavy(spec, link)))
                {
                    served.Add((run.Id, run.StartedUtc));
                }
            }
        }

        _heavyTests.Seed(served);
    }

    private void SetStatus(ResponderStatus status)
    {
        Volatile.Write(ref _status, status);
        ResponderStatusChanged?.Invoke(this, EventArgs.Empty);
    }

    [LoggerMessage(EventId = 8100, Level = LogLevel.Information, Message = "Responder listening on {Endpoint}, data port {DataPort}")]
    private static partial void LogListening(ILogger logger, IPEndPoint endpoint, int dataPort);

    [LoggerMessage(EventId = 8101, Level = LogLevel.Warning, Message = "Responder not listening: port {Port} {Failure}; suggested port {Suggested}")]
    private static partial void LogNotListening(ILogger logger, int port, ResponderFailure failure, int? suggested);

    [LoggerMessage(EventId = 8102, Level = LogLevel.Information, Message = "Engine stopped")]
    private static partial void LogStopped(ILogger logger);

    [LoggerMessage(EventId = 8103, Level = LogLevel.Information, Message = "The new port takes effect when the run in progress ends")]
    private static partial void LogRebindDeferred(ILogger logger);
}
