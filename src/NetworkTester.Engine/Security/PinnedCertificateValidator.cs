using Microsoft.Extensions.Logging;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.Engine.Security;

/// <summary>
/// The in-memory view of who may connect (protocol.md P-2): pinned fingerprints of non-revoked peers, the deny list
/// (revoked fingerprints), short-lived pending pins for the pairing dial-back (G11) and the pairing-window flag. Only
/// the fingerprint matters: subject, validity and chain are never looked at (P-7.4). Thread-safe.
/// </summary>
public sealed partial class PinnedCertificateValidator(IDeviceStore devices, TimeProvider time, ILogger<PinnedCertificateValidator> logger)
{
    private readonly Lock _lock = new();
    private readonly Dictionary<Fingerprint, DeviceId> _pins = [];
    private readonly HashSet<Fingerprint> _denied = [];
    private readonly Dictionary<Fingerprint, (DeviceId Peer, DateTimeOffset ExpiresUtc)> _pending = [];
    private volatile bool _pairingWindowOpen;

    /// <summary>Set by the pairing service only: any non-denied certificate may then connect for <c>pair</c>.</summary>
    public bool PairingWindowOpen
    {
        get => _pairingWindowOpen;
        set => _pairingWindowOpen = value;
    }

    /// <summary>Pins and deny list from the store; called at start and after a revoke. Pending pins are kept.</summary>
    public async Task ReloadAsync(CancellationToken ct)
    {
        var peers = await devices.ListPeersAsync(includeRevoked: true, ct).ConfigureAwait(false);
        lock (_lock)
        {
            _pins.Clear();
            _denied.Clear();
            foreach (var peer in peers.Where(p => !p.Fingerprint.IsEmpty))
            {
                if (peer.IsRevoked)
                {
                    _denied.Add(peer.Fingerprint);
                }
                else
                {
                    _pins[peer.Fingerprint] = peer.Id;
                }
            }

            foreach (var denied in _denied)
            {
                _pins.Remove(denied);
            }
        }

        var revoked = peers.Count(p => p.IsRevoked);
        var paired = peers.Count - revoked;
        LogReloaded(logger, paired, revoked);
    }

    public void Pin(Fingerprint fingerprint, DeviceId peer)
    {
        RequireFingerprint(fingerprint);
        lock (_lock)
        {
            if (_denied.Contains(fingerprint))
            {
                throw new InvalidOperationException("A denied identity cannot be pinned.");
            }

            foreach (var stale in _pins.Where(p => p.Value == peer && p.Key != fingerprint).Select(p => p.Key).ToList())
            {
                _pins.Remove(stale);
            }

            _pins[fingerprint] = peer;
            _pending.Remove(fingerprint);
        }
    }

    /// <summary><paramref name="deny"/> = revoke: the fingerprint is also deny-listed in memory.</summary>
    public void Unpin(Fingerprint fingerprint, bool deny)
    {
        RequireFingerprint(fingerprint);
        lock (_lock)
        {
            _pins.Remove(fingerprint);
            _pending.Remove(fingerprint);
            if (deny)
            {
                _denied.Add(fingerprint);
            }
        }
    }

    /// <summary>A pin for the pairing dial-back only, gone after <paramref name="lifetime"/> (G11). Never persisted.</summary>
    public void AddPending(Fingerprint fingerprint, DeviceId peer, TimeSpan lifetime)
    {
        RequireFingerprint(fingerprint);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(lifetime, TimeSpan.Zero);
        lock (_lock)
        {
            _pending[fingerprint] = (peer, time.GetUtcNow() + lifetime);
        }
    }

    /// <summary>Drops a pending pin early (a pairing exchange that failed after step 6).</summary>
    public void RemovePending(Fingerprint fingerprint)
    {
        lock (_lock)
        {
            _pending.Remove(fingerprint);
        }
    }

    /// <summary>Denied wins over everything, then pinned, then pending, then the open pairing window.</summary>
    internal CertificateVerdict Classify(Fingerprint presented)
    {
        if (presented.IsEmpty)
        {
            return new CertificateVerdict.Unknown();
        }

        lock (_lock)
        {
            if (_denied.Contains(presented))
            {
                return new CertificateVerdict.Denied();
            }

            if (_pins.TryGetValue(presented, out var peer))
            {
                return new CertificateVerdict.Pinned(peer);
            }

            if (TryGetPending(presented, out var pending))
            {
                return new CertificateVerdict.Pending(pending);
            }
        }

        return PairingWindowOpen ? new CertificateVerdict.PairOnly() : new CertificateVerdict.Unknown();
    }

    /// <summary>Client side: <paramref name="presented"/> is <paramref name="expectedPeer"/>'s pin (or its live pending pin).</summary>
    public bool IsExpected(Fingerprint presented, DeviceId expectedPeer)
    {
        if (presented.IsEmpty)
        {
            return false;
        }

        lock (_lock)
        {
            if (_denied.Contains(presented))
            {
                return false;
            }

            return (_pins.TryGetValue(presented, out var peer) && peer == expectedPeer)
                || (TryGetPending(presented, out var pending) && pending == expectedPeer);
        }
    }

    /// <summary>True when <paramref name="fingerprint"/> is on the deny list.</summary>
    public bool IsDenied(Fingerprint fingerprint)
    {
        lock (_lock)
        {
            return _denied.Contains(fingerprint);
        }
    }

    private static void RequireFingerprint(Fingerprint fingerprint)
    {
        if (fingerprint.IsEmpty)
        {
            throw new ArgumentException("The fingerprint is empty.", nameof(fingerprint));
        }
    }

    private bool TryGetPending(Fingerprint presented, out DeviceId peer)
    {
        if (_pending.TryGetValue(presented, out var entry))
        {
            if (entry.ExpiresUtc > time.GetUtcNow())
            {
                peer = entry.Peer;
                return true;
            }

            _pending.Remove(presented);
        }

        peer = default;
        return false;
    }

    [LoggerMessage(EventId = 7010, Level = LogLevel.Information, Message = "Pins reloaded: {Pinned} paired, {Denied} revoked")]
    private static partial void LogReloaded(ILogger logger, int pinned, int denied);
}
