using System.Text.Json.Serialization;

namespace NetworkTester.Domain.Specs;

/// <summary>
/// Base of the <c>$kind</c> test-spec hierarchy (protocol.md P-4.1). <see cref="Kind"/> is ignored by the
/// serialiser so it never appears next to the discriminator (PRP 02 G6).
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "$kind")]
[JsonDerivedType(typeof(UdpEchoSpec), "udpEcho")]
[JsonDerivedType(typeof(TcpConnectSpec), "tcpConnect")]
[JsonDerivedType(typeof(TcpThroughputSpec), "tcpThroughput")]
[JsonDerivedType(typeof(PathMtuSpec), "pathMtu")]
public abstract record TestSpec
{
    [JsonIgnore]
    public abstract TestKind Kind { get; }
}
