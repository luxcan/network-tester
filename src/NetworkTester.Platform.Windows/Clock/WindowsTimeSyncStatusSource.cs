using System.Runtime.InteropServices;
using Microsoft.Win32;
using NetworkTester.Domain.Clock;
using NetworkTester.Engine.Platform;
using NetworkTester.Platform.Windows.Interop;

namespace NetworkTester.Platform.Windows.Clock;

/// <summary>
/// Windows' view of the clock by the method <c>docs/spike-report.md</c> § 6 proved language-independent: the W32Time
/// configuration from the registry (read-only: <c>Type</c> and <c>NtpServer</c>) and the last successful sync from
/// <c>W32TimeQueryNTPProviderStatus</c> (struct sizes 24 / 56 B checked first). Nothing parses <c>w32tm</c> text (G1).
/// A stopped trigger-start service is a known state with no last sync (G2); an API that is missing, fails otherwise
/// or reports a layout this build does not trust makes the whole view <see cref="WindowsTimeStatus.Unknown"/>.
/// </summary>
public sealed class WindowsTimeSyncStatusSource : ITimeSyncStatusSource
{
    private const string ParametersKey = @"SYSTEM\CurrentControlSet\Services\W32Time\Parameters";
    private const string NtpClientProvider = "NtpClient";
    private const string LogonServerVariable = "LOGONSERVER";
    private static readonly ulong s_maxFileTime = (ulong)DateTime.MaxValue.ToFileTimeUtc();

    public WindowsTimeStatus Read()
    {
        if (ReadConfiguration() is not { } configuration || SyncKind(configuration.Type) is not { } syncing)
        {
            return WindowsTimeStatus.Unknown;
        }

        var source = ServerFor(configuration);
        if (!syncing)
        {
            return new WindowsTimeStatus(true, source, null, false, null);
        }

        var (known, lastSync) = QueryLastSync();
        return known ? new WindowsTimeStatus(true, source, lastSync, true, null) : WindowsTimeStatus.Unknown;
    }

    public string? ConfiguredTimeServer() => ReadConfiguration() is { } configuration ? ServerFor(configuration) : null;

    /// <summary>The first space-separated <c>NtpServer</c> entry with its ",0x…" flags stripped; null when there is none.</summary>
    internal static string? ParseNtpServerValue(string? value)
    {
        var first = value?.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        if (first is null)
        {
            return null;
        }

        var comma = first.IndexOf(',', StringComparison.Ordinal);
        var server = (comma < 0 ? first : first[..comma]).Trim();
        return server.Length == 0 ? null : server;
    }

    /// <summary>NTP / AllSync → the NtpServer entry; NT5DS → the logon domain controller (AllSync falls back to it); NoSync or unknown → null.</summary>
    internal static string? ServerFor(string type, string? ntpServer, string? logonServer)
    {
        var domainController = string.IsNullOrWhiteSpace(logonServer) ? null : logonServer.Trim().TrimStart('\\');
        return type.ToUpperInvariant() switch
        {
            "NTP" => ParseNtpServerValue(ntpServer),
            "NT5DS" => domainController,
            "ALLSYNC" => ParseNtpServerValue(ntpServer) ?? domainController,
            _ => null,
        };
    }

    /// <summary>True for a type that syncs, false for NoSync, null for a value this build does not know.</summary>
    private static bool? SyncKind(string type) => type.ToUpperInvariant() switch
    {
        "NTP" or "NT5DS" or "ALLSYNC" => true,
        "NOSYNC" => false,
        _ => null,
    };

    private static string? ServerFor(Configuration configuration) =>
        ServerFor(configuration.Type, configuration.NtpServer, Environment.GetEnvironmentVariable(LogonServerVariable));

    private static Configuration? ReadConfiguration()
    {
        try
        {
            using var parameters = Registry.LocalMachine.OpenSubKey(ParametersKey, writable: false);
            return parameters?.GetValue("Type") is string type
                ? new Configuration(type, parameters.GetValue("NtpServer") as string)
                : null;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    /// <summary>(known, last successful sync): a stopped service is known with no sync; any untrusted answer is not known.</summary>
    private static (bool Known, DateTimeOffset? LastSync) QueryLastSync()
    {
        try
        {
            var code = TimeNativeMethods.W32TimeQueryNTPProviderStatus(null, 0, NtpClientProvider, out var data);
            if (code == TimeNativeMethods.ServiceNotActive)
            {
                return (true, null);
            }

            if (code != 0 || data == 0)
            {
                return (false, null);
            }

            try
            {
                return ReadPeers(data);
            }
            finally
            {
                TimeNativeMethods.W32TimeBufferFree(data);
            }
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
        {
            return (false, null);
        }
    }

    private static (bool Known, DateTimeOffset? LastSync) ReadPeers(nint data)
    {
        var provider = Marshal.PtrToStructure<W32TimeNtpProviderData>(data);
        if (provider.Size != Marshal.SizeOf<W32TimeNtpProviderData>())
        {
            return (false, null);
        }

        var peerSize = Marshal.SizeOf<W32TimeNtpPeerInfo>();
        DateTimeOffset? last = null;
        for (var i = 0; i < provider.PeerInfoCount; i++)
        {
            var peer = Marshal.PtrToStructure<W32TimeNtpPeerInfo>(provider.PeerInfo + (i * peerSize));
            if (peer.Size != peerSize)
            {
                return (false, null);
            }

            if (peer.LastSuccessfulSync > 0 && peer.LastSuccessfulSync <= s_maxFileTime)
            {
                var sync = new DateTimeOffset(DateTime.FromFileTimeUtc((long)peer.LastSuccessfulSync));
                last = last is null || sync > last ? sync : last;
            }
        }

        return (true, last);
    }

    private sealed record Configuration(string Type, string? NtpServer);
}
