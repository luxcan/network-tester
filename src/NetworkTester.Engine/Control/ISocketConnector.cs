using System.Net;
using System.Net.Sockets;

namespace NetworkTester.Engine.Control;

/// <summary>The TCP connect step of <see cref="ControlDialer"/>, a seam so tests can make it time out (P-11).</summary>
internal interface ISocketConnector
{
    /// <summary>A connected socket, or <see cref="SocketException"/> / <see cref="OperationCanceledException"/>.</summary>
    Task<Socket> ConnectAsync(IPEndPoint remote, IPAddress? bindAddress, CancellationToken ct);
}
