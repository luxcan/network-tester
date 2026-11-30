using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>An in-memory <see cref="IDeviceStore"/> with the Storage semantics PRP 07 relies on (one local row, revoke = deny list).</summary>
internal sealed class FakeDeviceStore : IDeviceStore
{
    private readonly Lock _lock = new();
    private readonly Dictionary<DeviceId, PeerDevice> _peers = [];
    private readonly Dictionary<DeviceId, LinkSettings> _links = [];
    private readonly HashSet<Fingerprint> _denied = [];
    private LocalDevice? _local;

    public event EventHandler<PeerDevice>? PeerUpserted;

    public IReadOnlyList<PeerDevice> Peers
    {
        get
        {
            lock (_lock)
            {
                return [.. _peers.Values];
            }
        }
    }

    public Task<LocalDevice?> GetLocalAsync(CancellationToken ct)
    {
        lock (_lock)
        {
            return Task.FromResult(_local);
        }
    }

    public Task SaveLocalAsync(LocalDevice device, CancellationToken ct)
    {
        lock (_lock)
        {
            _local = device;
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<PeerDevice>> ListPeersAsync(bool includeRevoked, CancellationToken ct)
    {
        lock (_lock)
        {
            return Task.FromResult<IReadOnlyList<PeerDevice>>([.. _peers.Values.Where(p => includeRevoked || !p.IsRevoked)]);
        }
    }

    public Task<PeerDevice?> FindPeerAsync(DeviceId id, CancellationToken ct)
    {
        lock (_lock)
        {
            return Task.FromResult(_peers.GetValueOrDefault(id));
        }
    }

    public Task<PeerDevice?> FindPeerByFingerprintAsync(Fingerprint fingerprint, CancellationToken ct)
    {
        lock (_lock)
        {
            return Task.FromResult(_peers.Values.FirstOrDefault(p => p.Fingerprint == fingerprint));
        }
    }

    public Task UpsertPeerAsync(PeerDevice peer, CancellationToken ct)
    {
        lock (_lock)
        {
            if (_local?.Id == peer.Id)
            {
                throw new InvalidOperationException("A peer cannot have this device's id.");
            }

            _peers[peer.Id] = peer;
        }

        PeerUpserted?.Invoke(this, peer);
        return Task.CompletedTask;
    }

    public Task DeletePeerAsync(DeviceId peerId, CancellationToken ct)
    {
        lock (_lock)
        {
            _peers.Remove(peerId);
            _links.Remove(peerId);
        }

        return Task.CompletedTask;
    }

    /// <summary>While set and not complete, every link-settings read waits for it: a responder that never answers.</summary>
    public Task? LinkSettingsGate { get; set; }

    public async Task<LinkSettings> GetLinkSettingsAsync(DeviceId peerId, CancellationToken ct)
    {
        if (LinkSettingsGate is { } gate)
        {
            await gate.WaitAsync(ct);
        }

        lock (_lock)
        {
            return _links.GetValueOrDefault(peerId) ?? LinkSettings.DefaultFor(peerId);
        }
    }

    public Task SaveLinkSettingsAsync(LinkSettings settings, CancellationToken ct)
    {
        lock (_lock)
        {
            _links[settings.PeerId] = settings;
        }

        return Task.CompletedTask;
    }

    public Task RevokeAsync(DeviceId peerId, DateTimeOffset whenUtc, CancellationToken ct)
    {
        lock (_lock)
        {
            var peer = _peers.GetValueOrDefault(peerId) ?? throw new KeyNotFoundException($"No paired device {peerId}.");
            _peers[peerId] = peer with { RevokedUtc = whenUtc };
            _denied.Add(peer.Fingerprint);
        }

        return Task.CompletedTask;
    }

    public Task<bool> IsDeniedAsync(Fingerprint fingerprint, CancellationToken ct)
    {
        lock (_lock)
        {
            return Task.FromResult(_denied.Contains(fingerprint));
        }
    }
}
