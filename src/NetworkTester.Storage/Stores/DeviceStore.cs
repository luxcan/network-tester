using Microsoft.EntityFrameworkCore;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Persistence;
using NetworkTester.Storage.Entities;

namespace NetworkTester.Storage.Stores;

/// <summary>The local device, the peers and their pins, the deny list and per-link settings.</summary>
public sealed class DeviceStore(IDbContextFactory<NetworkTesterDbContext> contexts) : IDeviceStore
{
    public async Task<LocalDevice?> GetLocalAsync(CancellationToken ct)
    {
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var row = await context.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.IsLocal, ct).ConfigureAwait(false);
        return row is null ? null : ToLocal(row);
    }

    /// <summary>Keeps exactly one local row: a new identity replaces the old one.</summary>
    public async Task SaveLocalAsync(LocalDevice device, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(device);
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var locals = await context.Devices.Where(d => d.IsLocal).ToListAsync(ct).ConfigureAwait(false);
        context.Devices.RemoveRange(locals.Where(d => d.Id != device.Id.Value));
        var row = locals.FirstOrDefault(d => d.Id == device.Id.Value);
        if (row is null)
        {
            row = new DeviceEntity { Id = device.Id.Value, IsLocal = true };
            context.Devices.Add(row);
        }

        row.Name = device.Name;
        row.Hostname = device.Hostname;
        row.AdvertisedAddress = device.AdvertisedAddress;
        row.InterfaceAddress = device.InterfaceAddress;
        row.ControlPort = device.ControlPort;
        row.DataPort = device.DataPort;
        await context.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PeerDevice>> ListPeersAsync(bool includeRevoked, CancellationToken ct)
    {
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var rows = await context.Devices.AsNoTracking()
            .Where(d => !d.IsLocal && (includeRevoked || d.RevokedUtcTicks == null))
            .OrderBy(d => d.RevokedUtcTicks != null)
            .ThenBy(d => d.Name)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        return [.. rows.Select(ToPeer)];
    }

    public async Task<PeerDevice?> FindPeerAsync(DeviceId id, CancellationToken ct)
    {
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var row = await context.Devices.AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == id.Value && !d.IsLocal, ct)
            .ConfigureAwait(false);
        return row is null ? null : ToPeer(row);
    }

    /// <summary>The pinned peer with this fingerprint; a revoked row only when no live one has it.</summary>
    public async Task<PeerDevice?> FindPeerByFingerprintAsync(Fingerprint fingerprint, CancellationToken ct)
    {
        if (fingerprint.IsEmpty)
        {
            return null;
        }

        var hex = fingerprint.ToHex();
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var row = await context.Devices.AsNoTracking()
            .Where(d => !d.IsLocal && d.FingerprintHex == hex)
            .OrderBy(d => d.RevokedUtcTicks != null)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);
        return row is null ? null : ToPeer(row);
    }

    public async Task UpsertPeerAsync(PeerDevice peer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peer);
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var row = await context.Devices.FirstOrDefaultAsync(d => d.Id == peer.Id.Value, ct).ConfigureAwait(false);
        if (row is null)
        {
            row = new DeviceEntity { Id = peer.Id.Value };
            context.Devices.Add(row);
        }
        else if (row.IsLocal)
        {
            throw new InvalidOperationException("A peer cannot have this device's id.");
        }

        row.Name = peer.Name;
        row.Hostname = peer.Hostname;
        row.AdvertisedAddress = peer.AdvertisedAddress;
        row.LastResolvedAddress = peer.LastResolvedAddress;
        row.FingerprintHex = peer.Fingerprint.IsEmpty ? null : peer.Fingerprint.ToHex();
        row.AppVersion = peer.AppVersion;
        row.ProtocolVersion = peer.ProtocolVersion;
        row.PairedUtcTicks = peer.PairedUtc.UtcTicks;
        row.PairedBy = peer.PairedBy;
        row.DialDirections = (int)peer.DialDirections;
        row.ViaNat = peer.ViaNat;
        row.AddressChangedUtcTicks = peer.AddressChangedUtc?.UtcTicks;
        row.PreviousAddress = peer.PreviousAddress;
        row.RevokedUtcTicks = peer.RevokedUtc?.UtcTicks;
        row.UtcOffsetMinutes = peer.UtcOffsetMinutes;
        await context.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    public async Task DeletePeerAsync(DeviceId peerId, CancellationToken ct)
    {
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        context.Devices.RemoveRange(await context.Devices.Where(d => d.Id == peerId.Value && !d.IsLocal).ToListAsync(ct).ConfigureAwait(false));
        context.LinkSettings.RemoveRange(await context.LinkSettings.Where(l => l.PeerId == peerId.Value).ToListAsync(ct).ConfigureAwait(false));
        await context.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    public async Task<LinkSettings> GetLinkSettingsAsync(DeviceId peerId, CancellationToken ct)
    {
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var row = await context.LinkSettings.AsNoTracking()
            .FirstOrDefaultAsync(l => l.PeerId == peerId.Value, ct)
            .ConfigureAwait(false);
        return row is null
            ? LinkSettings.DefaultFor(peerId)
            : new LinkSettings(
                peerId,
                row.LinkSpeedMbps,
                row.MonitoringEnabled,
                row.AllowThroughputFromPeer,
                row.Metered,
                row.MeteredReportedByWindows,
                row.LastLightProfile);
    }

    public async Task SaveLinkSettingsAsync(LinkSettings settings, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(settings);
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var row = await context.LinkSettings.FirstOrDefaultAsync(l => l.PeerId == settings.PeerId.Value, ct).ConfigureAwait(false);
        if (row is null)
        {
            row = new LinkSettingsEntity { PeerId = settings.PeerId.Value };
            context.LinkSettings.Add(row);
        }

        row.LinkSpeedMbps = settings.LinkSpeedMbps;
        row.MonitoringEnabled = settings.MonitoringEnabled;
        row.AllowThroughputFromPeer = settings.AllowThroughputFromPeer;
        row.Metered = settings.Metered;
        row.MeteredReportedByWindows = settings.MeteredReportedByWindows;
        row.LastLightProfile = settings.LastLightProfile;
        await context.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Marks the peer revoked, drops its certificate and puts its fingerprint on the deny list, in one save.</summary>
    public async Task RevokeAsync(DeviceId peerId, DateTimeOffset whenUtc, CancellationToken ct)
    {
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var row = await context.Devices.FirstOrDefaultAsync(d => d.Id == peerId.Value && !d.IsLocal, ct).ConfigureAwait(false)
            ?? throw new KeyNotFoundException($"No paired device {peerId}.");
        row.RevokedUtcTicks = whenUtc.UtcTicks;
        row.CertificateDer = null;
        if (row.FingerprintHex is { } hex
            && !await context.RevokedIdentities.AnyAsync(r => r.FingerprintHex == hex, ct).ConfigureAwait(false))
        {
            context.RevokedIdentities.Add(new RevokedIdentityEntity
            {
                FingerprintHex = hex,
                DeviceId = row.Id,
                RevokedUtcTicks = whenUtc.UtcTicks,
            });
        }

        await context.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    public async Task<bool> IsDeniedAsync(Fingerprint fingerprint, CancellationToken ct)
    {
        if (fingerprint.IsEmpty)
        {
            return false;
        }

        var hex = fingerprint.ToHex();
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await context.RevokedIdentities.AnyAsync(r => r.FingerprintHex == hex, ct).ConfigureAwait(false);
    }

    private static LocalDevice ToLocal(DeviceEntity row) => new(
        new DeviceId(row.Id),
        row.Name,
        row.Hostname,
        row.AdvertisedAddress,
        row.InterfaceAddress,
        row.ControlPort ?? 0,
        row.DataPort ?? 0);

    private static PeerDevice ToPeer(DeviceEntity row) => new(
        new DeviceId(row.Id),
        row.Name,
        row.Hostname,
        row.AdvertisedAddress,
        row.LastResolvedAddress,
        row.FingerprintHex is { } hex ? Fingerprint.FromHex(hex) : default,
        row.AppVersion ?? string.Empty,
        row.ProtocolVersion ?? 0,
        StoredTime.FromTicks(row.PairedUtcTicks ?? 0),
        row.PairedBy ?? string.Empty,
        (DialDirections)row.DialDirections,
        row.ViaNat,
        StoredTime.FromTicks(row.AddressChangedUtcTicks),
        row.PreviousAddress,
        StoredTime.FromTicks(row.RevokedUtcTicks))
    {
        UtcOffsetMinutes = row.UtcOffsetMinutes,
    };
}
