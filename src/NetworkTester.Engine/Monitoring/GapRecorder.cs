using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.Engine.Monitoring;

/// <summary>
/// The monitoring gaps of link detail's chart (M-22, PRP 14 § Gaps): at most one OPEN gap per (peer, kind) - a second
/// open is a no-op, a close without an open is a no-op - plus closed gaps written in one go (a stall, a reboot).
/// HostDown is device-wide (peer null, contracts § 5.2). <c>LowDisk</c> belongs to PRP 05 and is never touched.
/// Thread-safe.
/// </summary>
internal sealed partial class GapRecorder(IGapStore gaps, ILogger logger) : IDisposable
{
    private readonly ConcurrentDictionary<(DeviceId? Peer, GapKind Kind), long> _open = new();
    private readonly SemaphoreSlim _write = new(1, 1);

    public bool IsOpen(DeviceId? peer, GapKind kind) => _open.ContainsKey((peer, kind));

    public void Dispose() => _write.Dispose();

    public async Task OpenAsync(DeviceId? peer, GapKind kind, DateTimeOffset startUtc, string? deviceName, CancellationToken ct)
    {
        await _write.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_open.ContainsKey((peer, kind)))
            {
                return;
            }

            var id = await gaps.OpenAsync(new Gap(0, peer, kind, startUtc, null, deviceName), ct).ConfigureAwait(false);
            _open[(peer, kind)] = id;
            LogOpened(logger, kind, peer);
        }
        finally
        {
            _write.Release();
        }
    }

    public async Task CloseAsync(DeviceId? peer, GapKind kind, DateTimeOffset endUtc, CancellationToken ct)
    {
        await _write.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!_open.TryRemove((peer, kind), out var id))
            {
                return;
            }

            await gaps.CloseAsync(id, endUtc, ct).ConfigureAwait(false);
        }
        finally
        {
            _write.Release();
        }
    }

    /// <summary>A gap whose end is already known (the stall detector, the reboot at start).</summary>
    public async Task RecordAsync(DeviceId? peer, GapKind kind, DateTimeOffset startUtc, DateTimeOffset endUtc, string? deviceName, CancellationToken ct)
    {
        if (endUtc <= startUtc)
        {
            return;
        }

        var id = await gaps.OpenAsync(new Gap(0, peer, kind, startUtc, null, deviceName), ct).ConfigureAwait(false);
        await gaps.CloseAsync(id, endUtc, ct).ConfigureAwait(false);
        LogOpened(logger, kind, peer);
    }

    /// <summary>
    /// At start: every gap a previous run of the app left open (its own close, a crash) ends - at the boot when it
    /// started before it, else now. Returns them as they were (still open), so the caller can tell what they covered.
    /// </summary>
    public async Task<IReadOnlyList<Gap>> CloseOrphansAsync(IEnumerable<DeviceId> peers, DateTimeOffset bootUtc, DateTimeOffset nowUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peers);
        var seen = new Dictionary<long, Gap>();
        foreach (var peer in peers.Select(p => (DeviceId?)p).Append(null))
        {
            foreach (var gap in await gaps.ListAsync(peer, nowUtc.AddSeconds(-1), nowUtc.AddSeconds(1), ct).ConfigureAwait(false))
            {
                if (gap.EndUtc is null && gap.Kind != GapKind.LowDisk && !_open.Values.Contains(gap.Id))
                {
                    seen.TryAdd(gap.Id, gap);
                }
            }
        }

        foreach (var gap in seen.Values)
        {
            var end = gap.StartUtc < bootUtc && bootUtc < nowUtc ? bootUtc : nowUtc;
            await gaps.CloseAsync(gap.Id, end < gap.StartUtc ? gap.StartUtc : end, ct).ConfigureAwait(false);
        }

        return [.. seen.Values];
    }

    [LoggerMessage(EventId = 14010, Level = LogLevel.Debug, Message = "Monitoring gap {Kind} recorded (peer {Peer})")]
    private static partial void LogOpened(ILogger logger, GapKind kind, DeviceId? peer);
}
