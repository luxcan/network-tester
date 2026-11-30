using System.Text.RegularExpressions;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Protocol.Tests.Architecture;

/// <summary>Protocol is pure, socket-free code (PRP 06 § 1, anti-patterns): no socket, TLS stream or timer.</summary>
public sealed partial class ProtocolSourceTests
{
    [Fact]
    public void ProtocolSources_UseNoSocketTlsOrTimer()
    {
        var files = SourceScanner.Files("NetworkTester.Protocol");

        var offenders = SourceScanner.Find(files, SocketTlsOrTimer()).Select(match => match.ToString()).ToList();

        files.Should().NotBeEmpty();
        offenders.Should().BeEmpty();
    }

    [GeneratedRegex(@"\b(Socket|SslStream|TcpClient|TcpListener|UdpClient|NetworkStream|Timer|PeriodicTimer|Task\.Delay|Thread\.Sleep)\b")]
    private static partial Regex SocketTlsOrTimer();
}
