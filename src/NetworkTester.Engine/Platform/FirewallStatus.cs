namespace NetworkTester.Engine.Platform;

/// <summary>
/// "Managed by" (<see cref="ManagedBy"/>: "Windows Defender Firewall", a Security Center product name such as
/// "Symantec Endpoint Protection", "No firewall is on" or "Unknown"), where that came from (<see cref="Source"/>:
/// "SecurityCenter" or "FirewallService") and the current network profiles ("Domain", "Private", "Public").
/// </summary>
public sealed record FirewallStatus(
    string ManagedBy,
    bool IsWindowsFirewall,
    string Source,
    IReadOnlyList<string> ActiveProfiles,
    bool PublicProfileActive)
{
    public const string SecurityCenterSource = "SecurityCenter";
    public const string FirewallServiceSource = "FirewallService";
    public const string WindowsFirewallName = "Windows Defender Firewall";
    public const string NoFirewallName = "No firewall is on";
    public const string UnknownName = "Unknown";

    /// <summary>Neither Security Center nor the firewall service could be read.</summary>
    public static FirewallStatus Unknown { get; } = new(UnknownName, false, FirewallServiceSource, [], false);
}
