using Microsoft.Extensions.Logging;
using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.Engine.Runs;

/// <summary>
/// At start, before the listener (no new run can race it): every run still <c>Running</c> was cut off by a crash or a
/// reboot — an orderly close saves "Stopped: app closed at …" itself (G7). A run that started before this PC booted
/// (boot = now − uptime, G10) reads "Failed: PC restarted at &lt;boot hh:mm&gt;", any other "Failed: app closed at
/// &lt;hh:mm&gt;" (its start, the last time this copy is known to have run it). Each gets its Test Activity row.
/// </summary>
public sealed partial class OrphanRunRecovery(
    IRunStore runs,
    IActivityLog activity,
    IDeviceStore devices,
    TimeProvider time,
    ILogger<OrphanRunRecovery> logger,
    Func<TimeSpan>? uptime = null)
{
    private readonly Func<TimeSpan> _uptime = uptime ?? (() => TimeSpan.FromMilliseconds(Environment.TickCount64));

    public async Task<int> RecoverAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var boot = now - _uptime();
        var zone = time.LocalTimeZone;
        var orphans = new List<Run>();
        var count = await runs.MarkOrphansFailedAsync(
            run =>
            {
                orphans.Add(run);
                return run.StartedUtc < boot
                    ? "PC restarted at " + DisplayText.TimeOfDay(boot, zone)
                    : "app closed at " + DisplayText.TimeOfDay(run.StartedUtc, zone);
            },
            ct).ConfigureAwait(false);

        var local = await devices.GetLocalAsync(ct).ConfigureAwait(false);
        foreach (var orphan in orphans)
        {
            var stored = await runs.GetAsync(orphan.Id, ct).ConfigureAwait(false) ?? orphan;
            var peer = await devices.FindPeerAsync(orphan.PeerId, ct).ConfigureAwait(false);
            var localName = local?.Name ?? stored.StartedBy.DeviceName;
            var peerName = peer?.Name ?? stored.PeerId.ToString();
            var (initiator, responder) = stored.IsInitiator ? (localName, peerName) : (peerName, localName);
            await activity.AppendAsync(RunActivityText.TestRow(stored, initiator, responder, null, now), ct).ConfigureAwait(false);
        }

        if (count > 0)
        {
            LogRecovered(logger, count);
        }

        return count;
    }

    [LoggerMessage(EventId = 8070, Level = LogLevel.Warning, Message = "{Count} run(s) were still marked running from an earlier start and are now failed")]
    private static partial void LogRecovered(ILogger logger, int count);
}
