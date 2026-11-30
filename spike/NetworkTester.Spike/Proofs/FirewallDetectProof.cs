using System.Diagnostics;
using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using NetworkTester.Spike.Reporting;

namespace NetworkTester.Spike.Proofs;

/// <summary>
/// firewall-detect: Security Center <c>FirewallProduct</c> / <c>AntiVirusProduct</c> (client SKUs only, G10), the
/// MpsSvc service, the Windows Firewall profiles through COM, and the network category of each connected profile.
/// All read-only, no admin.
/// </summary>
internal sealed class FirewallDetectProof : IProof
{
    public string Name => "firewall-detect";

    public bool Interactive => false;

    public Task<ProofResult> RunAsync(SpikeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var result = new ProofResult(Name, options.Label);
        result.Measure("Elevated", EnvironmentInfo.IsElevated() ? "yes" : "no");
        var stopwatch = Stopwatch.StartNew();

        var firewallProducts = Query(@"root\SecurityCenter2", "SELECT displayName, productState FROM FirewallProduct", result, "SecurityCenter2 FirewallProduct");
        Query(@"root\SecurityCenter2", "SELECT displayName, productState FROM AntiVirusProduct", result, "SecurityCenter2 AntiVirusProduct");
        var service = Query(@"root\cimv2", "SELECT State, StartMode FROM Win32_Service WHERE Name='MpsSvc'", result, "MpsSvc service");
        Query(@"root\StandardCimv2", "SELECT NetworkCategory, IPv4Connectivity FROM MSFT_NetConnectionProfile", result, "Network category (0 Public, 1 Private, 2 Domain)");

        var profilesEnabled = new List<string>();
        try
        {
            var policy = FirewallRules.Policy();
            var current = Convert.ToInt32(FirewallRules.Get(policy, "CurrentProfileTypes"), CultureInfo.InvariantCulture);
            foreach (var (bit, name) in new[] { (1, "Domain"), (2, "Private"), (4, "Public") })
            {
                var enabled = FirewallRules.Get(policy, "FirewallEnabled", bit) is true;
                result.Measure($"FwPolicy2 {name} profile", $"enabled {enabled}{((current & bit) != 0 ? ", CURRENT" : string.Empty)}, inbound default {(Convert.ToInt32(FirewallRules.Get(policy, "DefaultInboundAction", bit), CultureInfo.InvariantCulture) == 0 ? "Block" : "Allow")}");
                if (enabled && (current & bit) != 0)
                {
                    profilesEnabled.Add(name);
                }
            }
        }
        catch (COMException ex)
        {
            result.Measure("FwPolicy2", $"{ex.GetType().Name} 0x{ex.HResult:X8}: {ex.Message}");
        }

        var thirdParty = firewallProducts.Where(p => p.TryGetValue("displayName", out var n) && n.Length > 0).ToList();
        var mpsRunning = service.Any(s => s.TryGetValue("State", out var state) && state == "Running");
        var managedBy = thirdParty.Count > 0
            ? $"Managed by {thirdParty[0]["displayName"]} (Security Center)"
            : mpsRunning && profilesEnabled.Count > 0 ? "Managed by Windows Defender Firewall (inferred: no third-party FirewallProduct, MpsSvc running, current profile enabled)" : "Firewall off or unknown";
        result.Measure("Inferred \"Managed by\"", managedBy);
        result.Measure("Time taken ms", stopwatch.Elapsed.TotalMilliseconds, "0");
        result.Note("productState bit decoding is undocumented; raw values are recorded. Windows Server has no root\\SecurityCenter2: run this proof there to record the fallback (MpsSvc + FwPolicy2 only).");
        var proven = mpsRunning && managedBy.StartsWith("Managed by", StringComparison.Ordinal);
        result.Check("ManagedBy_Inferred_WithoutAdmin", proven, managedBy);
        result.Decide(proven, proven
            ? "Client build: \"Managed by\" is inferred without admin from Security Center + MpsSvc + FwPolicy2 (Server builds: not run)."
            : "\"Managed by\" could not be inferred on this build: PRP 20 shows the raw state.");
        return Task.FromResult(result);
    }

    private static List<Dictionary<string, string>> Query(string scope, string query, ProofResult result, string label)
    {
        var rows = new List<Dictionary<string, string>>();
        try
        {
            using var searcher = new ManagementObjectSearcher(scope, query);
            using var collection = searcher.Get();
            foreach (var item in collection)
            {
                using (item)
                {
                    var row = new Dictionary<string, string>();
                    foreach (var property in item.Properties)
                    {
                        row[property.Name] = property.Value switch
                        {
                            uint u when property.Name == "productState" => $"0x{u:X6}",
                            null => string.Empty,
                            var v => Convert.ToString(v, CultureInfo.InvariantCulture) ?? string.Empty,
                        };
                    }

                    rows.Add(row);
                }
            }

            result.Measure(label, rows.Count == 0 ? "none" : string.Join("; ", rows.Select(r => string.Join(", ", r.Select(kv => $"{kv.Key}={kv.Value}")))));
        }
        catch (ManagementException ex)
        {
            result.Measure(label, $"{ex.ErrorCode}: {ex.Message}");
        }
        catch (COMException ex)
        {
            result.Measure(label, $"COM 0x{ex.HResult:X8}: {ex.Message}");
        }

        return rows;
    }
}
