using System.Collections.Concurrent;
using NetworkTester.Domain.Clock;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Peers;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Support;

/// <summary>
/// An <see cref="IPeerDirectory"/> holding the peers a test adds. Writes are recorded (and fail with <see cref="Failure"/>
/// when set); <see cref="Changed"/> is raised on the calling thread, or on a pool thread through
/// <see cref="RaiseChangedOnPoolThreadAsync"/> like the engine does.
/// </summary>
internal sealed class FakePeerDirectory : IPeerDirectory
{
    private readonly List<PeerView> _peers = [];
    private readonly Lock _gate = new();

    public event EventHandler? Changed;

    public IReadOnlyList<PeerView> Peers
    {
        get
        {
            lock (_gate)
            {
                return [.. _peers];
            }
        }
    }

    public ConcurrentQueue<LinkSettings> SavedLinks { get; } = new();

    public ConcurrentQueue<(DeviceId PeerId, string Address)> AddressUpdates { get; } = new();

    public ConcurrentQueue<(DeviceId PeerId, string RevokedBy)> Revokes { get; } = new();

    /// <summary>Thrown by every write while set.</summary>
    public Exception? Failure { get; set; }

    /// <summary>Completes a <see cref="RevokeAsync"/> call; null completes it at once.</summary>
    public TaskCompletionSource? RevokeGate { get; set; }

    /// <summary>A peer as pairing leaves it: hostname = lower-case name + ".example.lan", address 10.20.0.5, both directions.</summary>
    public static PeerDevice NewPeer(string name, DateTimeOffset? revokedUtc = null) => new(
        new DeviceId(Guid.NewGuid()), name, name.ToLowerInvariant() + ".example.lan", "10.20.0.5", null,
        Fingerprint.FromHex(new string('A', 64)), "1.0.0", 1, TestTimes.Start, "a.lee", DialDirections.Both, false, null, null, revokedUtc);

    public static PeerStatus NewStatus(Reachability reachability = Reachability.Up) =>
        new(reachability, null, ClockStatus.Unknown, null, null, null);

    public FakePeerDirectory Add(string name, Reachability reachability = Reachability.Up, DateTimeOffset? revokedUtc = null)
    {
        var peer = NewPeer(name, revokedUtc);
        return Add(new PeerView(peer, LinkSettings.DefaultFor(peer.Id), NewStatus(reachability)));
    }

    public FakePeerDirectory Add(PeerView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        lock (_gate)
        {
            _peers.Add(view);
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return this;
    }

    /// <summary>Replaces the peer with <paramref name="view"/>'s id in place, without raising <see cref="Changed"/>.</summary>
    public void Set(PeerView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        lock (_gate)
        {
            var at = _peers.FindIndex(p => p.Peer.Id == view.Peer.Id);
            if (at < 0)
            {
                throw new InvalidOperationException("No such peer.");
            }

            _peers[at] = view;
        }
    }

    /// <summary>Puts the peers in <paramref name="order"/> (by name), without raising <see cref="Changed"/>.</summary>
    public void Reorder(params string[] order)
    {
        lock (_gate)
        {
            var byName = _peers.ToDictionary(p => p.Peer.Name, StringComparer.Ordinal);
            _peers.Clear();
            _peers.AddRange(order.Select(name => byName[name]));
        }
    }

    public void Remove(DeviceId peerId)
    {
        lock (_gate)
        {
            _peers.RemoveAll(p => p.Peer.Id == peerId);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public PeerView Find(string name) => Peers.Single(p => p.Peer.Name == name);

    public Task RaiseChangedOnPoolThreadAsync() => Task.Run(() => Changed?.Invoke(this, EventArgs.Empty));

    public Task SaveLinkSettingsAsync(LinkSettings settings, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ThrowIfFailing();
        SavedLinks.Enqueue(settings);
        return Task.CompletedTask;
    }

    public Task UpdateAddressAsync(DeviceId peerId, string address, CancellationToken ct)
    {
        ThrowIfFailing();
        AddressUpdates.Enqueue((peerId, address));
        return Task.CompletedTask;
    }

    public Task RevokeAsync(DeviceId peerId, string revokedBy, CancellationToken ct)
    {
        ThrowIfFailing();
        Revokes.Enqueue((peerId, revokedBy));
        return RevokeGate?.Task ?? Task.CompletedTask;
    }

    private void ThrowIfFailing()
    {
        if (Failure is { } failure)
        {
            throw failure;
        }
    }
}
