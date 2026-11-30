using System.Net.Sockets;

namespace NetworkTester.Engine.Platform;

/// <summary>OS-specific UDP socket options for the probe sockets (protocol.md P-8.3, P-12.2).</summary>
public interface IUdpSocketOptions
{
    /// <summary>IP_DONTFRAGMENT (IPv4) / IPV6_DONTFRAG (IPv6).</summary>
    void SetDontFragment(Socket socket, bool enabled);

    /// <summary>SIO_UDP_CONNRESET and SIO_UDP_NETRESET off: an ICMP error never breaks a receive loop (PRP 09 G6).</summary>
    void DisableConnReset(Socket socket);

    /// <summary>IP_RECVTTL / IP_RECVTOS where they can be read; false = bytes 28/29 stay 0xFF.</summary>
    bool TryEnableReceiveTtlTos(Socket socket);
}
