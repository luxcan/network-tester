using System.Text.Json.Serialization;

namespace NetworkTester.Domain.Specs;

/// <summary>Address family of a path MTU search. Wire names are "ipv4" / "ipv6" (protocol.md P-3).</summary>
public enum IpVersion
{
    [JsonStringEnumMemberName("ipv4")]
    IPv4,

    [JsonStringEnumMemberName("ipv6")]
    IPv6,
}
