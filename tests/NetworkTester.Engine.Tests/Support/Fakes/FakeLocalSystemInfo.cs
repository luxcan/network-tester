using System.Net;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>A PC called HQ with one adapter and no excluded ports unless a test sets them (PRP 22 T-9).</summary>
internal sealed class FakeLocalSystemInfo : ILocalSystemInfo
{
    public string Hostname { get; set; } = "hq.example.lan";

    public string UserName { get; set; } = "a.lee";

    public string OsBuild { get; set; } = "10.0.26300.0";

    public string PowerPlanName { get; set; } = "Balanced";

    public List<LocalAddress> Addresses { get; } = [new("Ethernet", IPAddress.Parse("10.20.0.5"))];

    public List<PortRange> Excluded { get; } = [];

    public IReadOnlyList<LocalAddress> LocalIPv4Addresses() => Addresses;

    public IReadOnlyList<PortRange> ExcludedPortRanges() => Excluded;
}
