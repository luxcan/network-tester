using System.Net.Sockets;

namespace NetworkTester.Engine.Runners.TcpConnect;

/// <summary>
/// The throughput slot of <see cref="TcpDataPort"/> (PRP 10): a socket whose valid 32-byte hello names an armed session
/// and purpose 2 or 3 is handed over; the sink owns it from then on.
/// </summary>
internal interface ITcpStreamSink
{
    void OnStream(Socket socket, uint streamIndex, uint purpose);
}
