using NetworkTester.Domain.Specs;

namespace NetworkTester.Protocol;

/// <summary>Capability strings exchanged in <c>Hello</c>/<c>HelloAck</c> (protocol.md P-6).</summary>
public static class Capabilities
{
    public const string UdpEcho = "udp-echo-v1";
    public const string TcpConnect = "tcp-connect-v1";
    public const string TcpThroughput = "tcp-tput-v1";
    public const string PathMtu = "path-mtu-v1";
    public const string HostMetrics = "host-metrics-v1";
    public const string Clock = "clock-v1";
    public const string PeerLink = "peer-link-v1";
    public const string Reachability = "reachability-v1";

    /// <summary>Every capability this build supports, in P-6 order.</summary>
    public static IReadOnlyList<string> All { get; } =
        [UdpEcho, TcpConnect, TcpThroughput, PathMtu, HostMetrics, Clock, PeerLink, Reachability];

    /// <summary>The capability a test kind needs before its <c>TestRequest</c> is sent.</summary>
    public static string For(TestKind kind) => kind switch
    {
        TestKind.UdpEcho => UdpEcho,
        TestKind.TcpConnect => TcpConnect,
        TestKind.TcpThroughput => TcpThroughput,
        TestKind.PathMtu => PathMtu,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown test kind."),
    };
}
