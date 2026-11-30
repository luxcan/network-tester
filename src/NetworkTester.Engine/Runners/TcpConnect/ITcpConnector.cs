using System.Net;
using NetworkTester.Engine.Timing;

namespace NetworkTester.Engine.Runners.TcpConnect;

/// <summary>One timed TCP handshake (M-12); a seam so tests can force a time-out without waiting for one.</summary>
internal interface ITcpConnector
{
    /// <summary>Blocks the calling (dedicated) thread for at most <paramref name="timeout"/>; the socket is reset afterwards.</summary>
    TcpConnectResult Connect(IPEndPoint peer, TimeSpan timeout, IMonotonicClock clock);
}
