namespace NetworkTester.Engine.Platform;

/// <summary>Facts about this PC and the signed-in user (Settings, device name, port checks).</summary>
public interface ILocalSystemInfo
{
    /// <summary>The DNS host name, not the NetBIOS name (PRP 05 G12).</summary>
    string Hostname { get; }

    string UserName { get; }

    string OsBuild { get; }

    /// <summary>The active power plan's name (contracts gap C-G11, PRP 13): "Balanced", "High performance", … The self-test reports it; nothing judges it.</summary>
    string PowerPlanName { get; }

    /// <summary>IPv4 addresses of the adapters that are up, for the Settings interface picker.</summary>
    IReadOnlyList<LocalAddress> LocalIPv4Addresses();

    /// <summary>Port ranges Windows keeps for itself (netsh excludedportrange); empty when they cannot be read.</summary>
    IReadOnlyList<PortRange> ExcludedPortRanges();
}
