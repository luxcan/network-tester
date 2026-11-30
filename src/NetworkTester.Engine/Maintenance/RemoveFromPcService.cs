using Microsoft.Extensions.Logging;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Maintenance;

/// <summary>
/// "Remove from this PC" (PRP 20 § 5): counts the rules whose program is THIS exe (<see cref="IAppPaths.ExecutablePath"/>,
/// never another path), asks the remover to delete them only when there are some (so no UAC prompt for nothing), words
/// the report and writes one <c>RemoveFromPc</c> Activity row. The only change the app ever makes outside its folder is
/// that deletion (G7).
/// </summary>
public sealed partial class RemoveFromPcService(
    IAppPaths paths,
    IFirewallRuleReader reader,
    IFirewallRuleRemover remover,
    IFirewallInfo firewall,
    IActivityLog activity,
    IDeviceStore devices,
    ILocalSystemInfo system,
    TimeProvider time,
    ILogger<RemoveFromPcService> logger) : IRemoveFromPcService
{
    public string ConfirmationText => RemoveReportText.Confirmation;

    public async Task<RemoveFromPcResult> RemoveAsync(string requestedBy, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestedBy);
        var exe = paths.ExecutablePath;
        var status = await StatusAsync(ct).ConfigureAwait(false);
        RemovalReport report;
        try
        {
            var before = await Task.Run(() => reader.CountRulesForProgram(exe), ct).ConfigureAwait(false);
            report = before == 0 ? RemovalReport.NothingFound : await remover.RemoveRulesForProgramAsync(exe, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
        {
            LogRemovalFailed(logger, ex);
            report = new RemovalReport(0, 0, [], false, false, ex.Message);
        }

        var local = await devices.GetLocalAsync(ct).ConfigureAwait(false);
        var entry = SettingsActivityText.RemoveFromPc(local?.Name ?? system.Hostname, requestedBy, report, time.GetUtcNow());
        await activity.AppendAsync(entry, ct).ConfigureAwait(false);
        return RemoveReportText.Build(report, status);
    }

    private async Task<FirewallStatus> StatusAsync(CancellationToken ct)
    {
        try
        {
            return await firewall.GetStatusAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
        {
            LogStatusFailed(logger, ex);
            return FirewallStatus.Unknown;
        }
    }

    [LoggerMessage(EventId = 20020, Level = LogLevel.Error, Message = "Remove from this PC could not run")]
    private static partial void LogRemovalFailed(ILogger logger, Exception exception);

    [LoggerMessage(EventId = 20021, Level = LogLevel.Warning, Message = "The firewall state could not be read for Remove from this PC")]
    private static partial void LogStatusFailed(ILogger logger, Exception exception);
}
