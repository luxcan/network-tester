namespace NetworkTester.Engine.Runners.TcpConnect;

/// <summary>Told by <see cref="TcpDataPort"/> about connect-time attempts from its session's source address (P-12.4).</summary>
internal interface ITcpConnectSink
{
    /// <summary>An attempt from the armed source address was accepted (the handshake completed in the kernel).</summary>
    void OnAttemptAccepted();

    /// <summary>The initiator closed it (RST or FIN) with no bytes sent: a completed connect-time attempt.</summary>
    void OnAttemptClosedByPeer();
}
