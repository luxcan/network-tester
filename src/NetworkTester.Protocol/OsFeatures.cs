namespace NetworkTester.Protocol;

/// <summary>OS feature strings exchanged in <c>Hello</c>/<c>HelloAck</c> (protocol.md P-6): degrade explicitly, never fail oddly.</summary>
public static class OsFeatures
{
    public const string Tls13 = "tls13";
    public const string TcpInfoV1 = "tcp-info-v1";
    public const string IpRecvTtl = "ip-recvttl";
    public const string IpRecvTos = "ip-recvtos";
    public const string Uso = "uso";
    public const string HiresTimer = "hires-timer";
}
