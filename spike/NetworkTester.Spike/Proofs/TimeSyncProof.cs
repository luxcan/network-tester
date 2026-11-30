using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Runtime.InteropServices;
using NetworkTester.Spike.Interop;
using NetworkTester.Spike.Reporting;

namespace NetworkTester.Spike.Proofs;

/// <summary>
/// timesync: every candidate for a language-independent Windows time status (W32Time configuration,
/// <c>W32TimeQueryNTPProviderStatus</c>, Time-Service event ids and insertion strings,
/// <c>GetSystemTimeAdjustmentPrecise</c>) against the <c>w32tm /query /status /verbose</c> text baseline (G11).
/// </summary>
internal sealed class TimeSyncProof : IProof
{
    private static readonly string[] s_nonIdentifyingSources =
    [
        TimeConfiguration.WindowsDefaultServer, "Local CMOS Clock", "Free-running System Clock", "VM IC Time Synchronization Provider",
    ];

    public string Name => "timesync";

    public bool Interactive => false;

    public async Task<ProofResult> RunAsync(SpikeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var result = new ProofResult(Name, options.Label);
        result.Measure("Display language", CultureInfo.CurrentUICulture.Name);

        var configuration = TimeConfiguration.Read();
        result.Measure("Registry: Type / server / flags / entries", $"{configuration.Type} / {configuration.DisplayServer} / {configuration.ServerFlags} / {configuration.ServerCount}");

        var apiLastSync = ProviderStatus(result);
        var eventLastSync = TimeServiceEvents(result);

        try
        {
            result.Measure("GetSystemTimeAdjustmentPrecise", NativeMethods.GetSystemTimeAdjustmentPrecise(out var adjustment, out var increment, out var disabled)
                ? $"adjustment {adjustment} x100ns, increment {increment} x100ns, adjustment disabled {disabled}"
                : $"failed: Win32 {Marshal.GetLastPInvokeError()}");
        }
        catch (EntryPointNotFoundException ex)
        {
            result.Measure("GetSystemTimeAdjustmentPrecise", $"not exported: {ex.Message}");
        }

        var baseline = await RunW32tmAsync("/query /status /verbose", result, cancellationToken);
        var baselineLastSync = EnglishLine(baseline, "Last Successful Sync Time:");
        var baselineSource = EnglishLine(baseline, "Source:");
        result.Measure("w32tm baseline (English labels, comparison only): source", baselineSource is null ? "label not found" : RedactSource(baselineSource));
        result.Measure("w32tm baseline: last successful sync", baselineLastSync ?? "label not found");
        result.Measure("w32tm baseline: line count", baseline.Split('\n').Length);

        var proven = apiLastSync is not null || eventLastSync is not null;
        result.Check("WindowsView_SourceAndLastSync_WithoutParsingText", proven,
            $"API last sync {apiLastSync?.ToString("O", CultureInfo.InvariantCulture) ?? "none"}, latest sync event {eventLastSync?.ToString("O", CultureInfo.InvariantCulture) ?? "none"}");
        result.Note("A non-English display language and a CMOS-only (sync disabled) PC need the user; the decision never parses w32tm text.");
        result.Decide(proven, proven
            ? "Source type (registry Type), last sync (W32TimeQueryNTPProviderStatus and/or Time-Service event ids 35/37) are read without localised text: PRP 12 uses them."
            : "No language-independent last-sync source on this build: PRP 12's Windows view = Unknown, status never better than Unverified.");
        return result;
    }

    private static DateTimeOffset? ProviderStatus(ProofResult result)
    {
        try
        {
            var code = NativeMethods.W32TimeQueryNTPProviderStatus(null, 0, "NtpClient", out var data);
            if (code != 0)
            {
                result.Measure("W32TimeQueryNTPProviderStatus", $"error 0x{code:X8}");
                return null;
            }

            try
            {
                var provider = Marshal.PtrToStructure<W32TimeNtpProviderData>(data);
                var peerSize = Marshal.SizeOf<W32TimeNtpPeerInfo>();
                result.Measure("W32TimeQueryNTPProviderStatus", $"ok, size {provider.Size} (expected {Marshal.SizeOf<W32TimeNtpProviderData>()}), error 0x{provider.Error:X8}, peers {provider.PeerInfoCount}");
                DateTimeOffset? last = null;
                for (var i = 0; i < provider.PeerInfoCount; i++)
                {
                    var peer = Marshal.PtrToStructure<W32TimeNtpPeerInfo>(provider.PeerInfo + (i * peerSize));
                    if (peer.Size != peerSize)
                    {
                        result.Measure($"Peer {i}", $"size {peer.Size} != {peerSize}: layout not trusted");
                        continue;
                    }

                    DateTimeOffset? peerLast = peer.LastSuccessfulSync == 0 ? null : new DateTimeOffset(DateTime.FromFileTimeUtc((long)peer.LastSuccessfulSync));
                    result.Measure($"Peer {i}", $"stratum {peer.Stratum}, reachability 0x{peer.Reachability:X2}, mode {peer.Mode}, last sync {peerLast?.ToString("O", CultureInfo.InvariantCulture) ?? "never"}, last error 0x{peer.LastSyncError:X8}, valid data {peer.ValidDataCounter}, poll 2^{peer.PeerPollInterval}s");
                    if (peerLast is { } value && (last is null || value > last))
                    {
                        last = value;
                    }
                }

                return last;
            }
            finally
            {
                NativeMethods.W32TimeBufferFree(data);
            }
        }
        catch (EntryPointNotFoundException ex)
        {
            result.Measure("W32TimeQueryNTPProviderStatus", $"not exported: {ex.Message}");
            return null;
        }
        catch (DllNotFoundException ex)
        {
            result.Measure("W32TimeQueryNTPProviderStatus", $"w32time.dll not found: {ex.Message}");
            return null;
        }
    }

    private static DateTimeOffset? TimeServiceEvents(ProofResult result)
    {
        const string Query = "*[System[Provider[@Name='Microsoft-Windows-Time-Service'] and (EventID=35 or EventID=37 or EventID=36 or EventID=129 or EventID=134 or EventID=158)]]";
        try
        {
            using var reader = new EventLogReader(new EventLogQuery("System", PathType.LogName, Query) { ReverseDirection = true });
            var seen = new List<string>();
            DateTimeOffset? lastSync = null;
            for (var i = 0; i < 8; i++)
            {
                using var record = reader.ReadEvent();
                if (record is null)
                {
                    break;
                }

                var when = record.TimeCreated is { } t ? new DateTimeOffset(t.ToUniversalTime()) : (DateTimeOffset?)null;
                seen.Add($"id {record.Id} at {when?.ToString("O", CultureInfo.InvariantCulture) ?? "?"} ({record.Properties.Count} insertion strings)");
                if (record.Id is 35 or 37 && lastSync is null)
                {
                    lastSync = when;
                }
            }

            result.Measure("System log Time-Service events (latest first)", seen.Count == 0 ? "none" : string.Join("; ", seen));
            return lastSync;
        }
        catch (EventLogException ex)
        {
            result.Measure("System log Time-Service events", $"{ex.GetType().Name}: {ex.Message}");
            return null;
        }
        catch (UnauthorizedAccessException ex)
        {
            result.Measure("System log Time-Service events", $"access denied: {ex.Message}");
            return null;
        }
    }

    private static async Task<string> RunW32tmAsync(string arguments, ProofResult result, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo("w32tm.exe", arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var process = Process.Start(start) ?? throw new InvalidOperationException("w32tm did not start.");
        // Both pipes are drained at once: a full stderr pipe would otherwise block w32tm and this wait.
        var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        var output = await outputTask;
        var error = await errorTask;
        if (process.ExitCode != 0)
        {
            var firstLine = error.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "no stderr text";
            result.Measure("w32tm baseline: exit code", $"{process.ExitCode}: {firstLine}");
        }

        return output;
    }

    private static string? EnglishLine(string text, string label) =>
        text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith(label, StringComparison.Ordinal))?[label.Length..].Trim();

    /// <summary>
    /// The selected peer may be any NtpServer entry or the domain controller's FQDN (G16), so the value is kept only
    /// when it is the Windows default server or a local clock source that names no machine.
    /// </summary>
    private static string RedactSource(string source) =>
        s_nonIdentifyingSources.Any(known => source.StartsWith(known, StringComparison.OrdinalIgnoreCase))
            ? source
            : $"source present ({Redactor.Mark})";
}
