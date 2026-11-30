using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Security;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Support.Control;

/// <summary>
/// A man in the middle that terminates TLS on both sides with ITS OWN certificate and relays every frame unchanged
/// (PairAsync_MitmTerminatingTls_FailsAndPinsNothing). It accepts any certificate, as an attacker would.
/// </summary>
internal sealed class TlsTerminatingProxy : IAsyncDisposable
{
    private readonly Socket _listener;
    private readonly Task _relay;
    private readonly CancellationTokenSource _stop = new();

    private TlsTerminatingProxy(Socket listener, DeviceIdentity identity, int targetPort)
    {
        _listener = listener;
        _relay = RelayAsync(identity, targetPort);
    }

    public int Port => ((IPEndPoint)_listener.LocalEndPoint!).Port;

    public static TlsTerminatingProxy Start(DeviceIdentity identity, int targetPort)
    {
        var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        listener.Listen(1);
        return new TlsTerminatingProxy(listener, identity, targetPort);
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Dispose();
        await AsyncAssert.CompletesAsync(_relay);
        _stop.Dispose();
    }

    private static async Task PumpAsync(Stream from, Stream to)
    {
        while (await RawFrames.ReadAsync(from) is { } envelope)
        {
            try
            {
                await RawFrames.WriteAsync(to, envelope);
            }
            catch (IOException)
            {
                return;
            }
        }
    }

    private async Task RelayAsync(DeviceIdentity identity, int targetPort)
    {
        Socket accepted;
        try
        {
            accepted = await _listener.AcceptAsync(_stop.Token);
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException)
        {
            return;
        }

        using var upstreamSocket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        await upstreamSocket.ConnectAsync(new IPEndPoint(IPAddress.Loopback, targetPort));
        await using var victim = new SslStream(new NetworkStream(accepted, ownsSocket: true));
        await using var upstream = new SslStream(new NetworkStream(upstreamSocket, ownsSocket: false));
        await victim.AuthenticateAsServerAsync(TlsOptions.Server(identity, _ => true), _stop.Token);
        await upstream.AuthenticateAsClientAsync(TlsOptions.Client(identity, "networktester-peer", _ => true), _stop.Token);
        var toServer = PumpAsync(victim, upstream);
        var toClient = PumpAsync(upstream, victim);
        await Task.WhenAny(toServer, toClient);
    }
}
