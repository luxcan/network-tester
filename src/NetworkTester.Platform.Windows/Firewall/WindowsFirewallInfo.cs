using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Platform.Windows.Firewall;

/// <summary>
/// "Managed by" without administrator rights (PRP 20 § 5, Spike § 8): a third-party firewall that Security Center
/// (<c>root\SecurityCenter2</c> <c>FirewallProduct</c>) lists as on is named; otherwise Windows Defender Firewall when it is
/// on for a current profile (Security Center usually lists no product then, G1). Windows Server has no Security Center:
/// the firewall service's own profile state is used. The answer is kept for a minute (WMI takes seconds).
/// </summary>
public sealed partial class WindowsFirewallInfo(TimeProvider time, ILogger<WindowsFirewallInfo> logger) : IFirewallInfo
{
    private static readonly TimeSpan s_cacheFor = TimeSpan.FromMinutes(1);

    private volatile CachedStatus? _cached;

    public async Task<FirewallStatus> GetStatusAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        if (_cached is { } cached && now - cached.ReadUtc < s_cacheFor)
        {
            return cached.Status;
        }

        var status = await Task.Run(Read, ct).ConfigureAwait(false);
        _cached = new CachedStatus(status, now);
        return status;
    }

    /// <summary>The pure decision of § 5's pseudocode: the first third-party product that is on, else Windows' own firewall.</summary>
    internal static FirewallStatus Decide(IReadOnlyList<(string Name, uint State)>? products, IReadOnlyList<string> currentProfiles, IReadOnlyList<string> enabledProfiles)
    {
        var source = products is null ? FirewallStatus.FirewallServiceSource : FirewallStatus.SecurityCenterSource;
        var third = products?.FirstOrDefault(p => p.Name.Length > 0 && ProductStateDecoder.IsOn(p.State) && !IsMicrosoft(p.Name));
        var publicActive = currentProfiles.Contains(FirewallPolicy.PublicProfile, StringComparer.Ordinal);
        if (third is { Name: { Length: > 0 } name })
        {
            return new FirewallStatus(name, false, source, currentProfiles, publicActive);
        }

        var managedBy = enabledProfiles.Count > 0 ? FirewallStatus.WindowsFirewallName : FirewallStatus.NoFirewallName;
        return new FirewallStatus(managedBy, true, source, currentProfiles, publicActive);
    }

    private static bool IsMicrosoft(string name) =>
        name.StartsWith("Windows ", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Microsoft ", StringComparison.OrdinalIgnoreCase);

    private FirewallStatus Read()
    {
        var products = ReadSecurityCenter();
        try
        {
            var (current, enabled) = FirewallPolicy.Profiles();
            return Decide(products, current, enabled);
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or InvalidCastException or System.Reflection.TargetInvocationException or FormatException)
        {
            LogPolicyUnreadable(logger, ex);
            return products is { Count: > 0 } ? Decide(products, [], []) : FirewallStatus.Unknown;
        }
    }

    /// <summary>Null when Security Center is absent (Windows Server) or unreadable: the firewall service decides alone.</summary>
    private List<(string Name, uint State)>? ReadSecurityCenter()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\SecurityCenter2", "SELECT displayName, productState FROM FirewallProduct");
            using var found = searcher.Get();
            var products = new List<(string, uint)>();
            foreach (var item in found)
            {
                using (item)
                {
                    var name = item["displayName"] as string ?? string.Empty;
                    var state = item["productState"] is uint value ? value : 0u;
                    products.Add((name.Trim(), state));
                }
            }

            return products;
        }
        catch (ManagementException ex) when (ex.ErrorCode == ManagementStatus.InvalidNamespace)
        {
            return null;
        }
        catch (Exception ex) when (ex is ManagementException or COMException or UnauthorizedAccessException)
        {
            LogSecurityCenterUnreadable(logger, ex);
            return null;
        }
    }

    private sealed record CachedStatus(FirewallStatus Status, DateTimeOffset ReadUtc);

    [LoggerMessage(EventId = 20004, Level = LogLevel.Warning, Message = "Security Center could not be read; the firewall service's state is used")]
    private static partial void LogSecurityCenterUnreadable(ILogger logger, Exception exception);

    [LoggerMessage(EventId = 20005, Level = LogLevel.Warning, Message = "The Windows Firewall policy could not be read")]
    private static partial void LogPolicyUnreadable(ILogger logger, Exception exception);
}
