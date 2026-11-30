using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Security;
using NetworkTester.Protocol;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Support.Control;

/// <summary>
/// A mutual-TLS pair on loopback with the P-2 options, both sides accepting any certificate: for tests of
/// <see cref="ControlConnection"/> and of raw frames, below the listener and the dialler.
/// </summary>
internal sealed class TlsLoopback : IAsyncDisposable
{
    private TlsLoopback(SslStream server, SslStream client, IPEndPoint serverEnd, IPEndPoint clientEnd)
    {
        Server = server;
        Client = client;
        ServerEndPoint = serverEnd;
        ClientEndPoint = clientEnd;
    }

    public SslStream Server { get; }

    public SslStream Client { get; }

    public IPEndPoint ServerEndPoint { get; }

    public IPEndPoint ClientEndPoint { get; }

    public static async Task<TlsLoopback> ConnectAsync(DeviceIdentity server, DeviceIdentity client)
    {
        using var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        listener.Listen(1);
        var clientSocket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        var accept = listener.AcceptAsync();
        await clientSocket.ConnectAsync(listener.LocalEndPoint!);
        var serverSocket = await accept;
        var serverEnd = (IPEndPoint)serverSocket.LocalEndPoint!;
        var clientEnd = (IPEndPoint)clientSocket.LocalEndPoint!;
        var serverStream = new SslStream(new NetworkStream(serverSocket, ownsSocket: true));
        var clientStream = new SslStream(new NetworkStream(clientSocket, ownsSocket: true));
        var serverTask = serverStream.AuthenticateAsServerAsync(TlsOptions.Server(server, _ => true), CancellationToken.None);
        var clientTask = clientStream.AuthenticateAsClientAsync(TlsOptions.Client(client, "networktester-peer", _ => true), CancellationToken.None);
        await AsyncAssert.CompletesAsync(Task.WhenAll(serverTask, clientTask));
        return new TlsLoopback(serverStream, clientStream, serverEnd, clientEnd);
    }

    /// <summary>The server end as an established connection (Hello already "exchanged").</summary>
    public ControlConnection ServerConnection(TimeProvider time, string purpose = ControlPurposes.Test)
    {
        var connection = new ControlConnection(Server, isServerSide: true, default, ClientEndPoint, ServerEndPoint, time, NullLogger.Instance);
        connection.Start();
        connection.Establish(purpose, null, ProtocolVersions.Max, null, null);
        return connection;
    }

    /// <summary>The client end as an established connection.</summary>
    public ControlConnection ClientConnection(TimeProvider time, string purpose = ControlPurposes.Test)
    {
        var connection = new ControlConnection(Client, isServerSide: false, default, ServerEndPoint, ClientEndPoint, time, NullLogger.Instance);
        connection.Start();
        connection.Establish(purpose, null, ProtocolVersions.Max, null, null);
        return connection;
    }

    public async ValueTask DisposeAsync()
    {
        await Server.DisposeAsync();
        await Client.DisposeAsync();
    }
}
