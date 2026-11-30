using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Platform.Windows.Firewall;

/// <summary>
/// "Remove from this PC" (FEATURES 2.7.7): ONE elevated <c>netsh advfirewall firewall delete rule</c> filtered by this
/// exe's full path (one UAC prompt, no cmd.exe in between), then the rules are counted again without elevation. The
/// report comes from the counts, never from netsh's exit code or output (G4). Deletion only: nothing is ever created or
/// changed. PRP 21's <c>Remove.cmd</c> is tested against <see cref="DeleteRuleArgumentsFormat"/>.
/// </summary>
public sealed partial class NetshFirewallRuleRemover(ILogger<NetshFirewallRuleRemover> logger) : IFirewallRuleRemover
{
    /// <summary>The only netsh arguments this app ever sends; <c>name=all</c> never goes without <c>program=</c>.</summary>
    public const string DeleteRuleArgumentsFormat = "advfirewall firewall delete rule name=all program=\"{0}\"";

    private const int ErrorCancelled = 1223;

    public async Task<RemovalReport> RemoveRulesForProgramAsync(string exePath, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exePath);
        var before = WindowsFirewallRuleReader.RuleNamesForProgram(exePath);
        if (before.Count == 0)
        {
            return RemovalReport.NothingFound;
        }

        string arguments;
        try
        {
            arguments = NetshCommand.DeleteRuleArguments(exePath);
        }
        catch (ArgumentException ex)
        {
            return new RemovalReport(before.Count, before.Count, before, false, false, ex.Message);
        }

        var start = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "netsh.exe"),
            Arguments = arguments,
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        try
        {
            using var process = Process.Start(start) ?? throw new Win32Exception("netsh did not start.");
            await process.WaitForExitAsync(ct).ConfigureAwait(false);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            // G3: the user declined the administrator approval. Never retried.
            LogCancelled(logger);
            return new RemovalReport(before.Count, before.Count, before, true, true, null);
        }
        catch (Win32Exception ex)
        {
            LogFailed(logger, ex.NativeErrorCode, ex);
            return new RemovalReport(before.Count, before.Count, before, false, true, ex.Message);
        }

        var after = WindowsFirewallRuleReader.RuleNamesForProgram(exePath);
        LogRemoved(logger, before.Count, after.Count);
        return new RemovalReport(before.Count, after.Count, after, false, true, null);
    }

    [LoggerMessage(EventId = 20001, Level = LogLevel.Information, Message = "Remove from this PC: administrator approval was not given")]
    private static partial void LogCancelled(ILogger logger);

    [LoggerMessage(EventId = 20002, Level = LogLevel.Warning, Message = "Remove from this PC: netsh could not start (error {Code})")]
    private static partial void LogFailed(ILogger logger, int code, Exception exception);

    [LoggerMessage(EventId = 20003, Level = LogLevel.Information, Message = "Remove from this PC: {Before} firewall rules for this exe before, {After} after")]
    private static partial void LogRemoved(ILogger logger, int before, int after);
}
