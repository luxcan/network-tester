namespace NetworkTester.Protocol.Serialization;

/// <summary>The <c>$kind</c> values of the <c>TestSpec</c> hierarchy's <c>[JsonDerivedType]</c>s (PRP 02, protocol.md P-4.1).</summary>
public static class SpecKinds
{
    public const string UdpEcho = "udpEcho";
    public const string TcpConnect = "tcpConnect";
    public const string TcpThroughput = "tcpThroughput";
    public const string PathMtu = "pathMtu";

    /// <summary>False → the responder answers <c>TestReject{unknownKind}</c> and keeps the connection (PRP 06 G6).</summary>
    public static bool IsKnown(string? kind) => kind is UdpEcho or TcpConnect or TcpThroughput or PathMtu;
}
