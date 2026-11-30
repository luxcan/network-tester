using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace NetworkTester.Spike.Proofs;

/// <summary>
/// One protocol.md P-2 handshake on loopback: mutual TLS, both sides pin the other's SHA-256 fingerprint, chain and
/// name errors ignored, no revocation check.
/// </summary>
internal static class TlsHandshake
{
    public static async Task<TlsOutcome> RunAsync(StrategyCertificate server, StrategyCertificate client, SslProtocols protocols, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(client);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        using var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        listener.Listen(1);
        using var clientSocket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        var accept = listener.AcceptAsync(timeout.Token).AsTask();
        await clientSocket.ConnectAsync(listener.LocalEndPoint!, timeout.Token);
        using var serverSocket = await accept;
        await using var serverStream = new SslStream(new NetworkStream(serverSocket, ownsSocket: false));
        await using var clientStream = new SslStream(new NetworkStream(clientSocket, ownsSocket: false));

        var serverOptions = new SslServerAuthenticationOptions
        {
            ClientCertificateRequired = true,
            EnabledSslProtocols = protocols,
            CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
            RemoteCertificateValidationCallback = (_, certificate, _, _) => Pin(certificate) == client.Pin,
        };
        if (server.Context is not null)
        {
            serverOptions.ServerCertificateContext = server.Context;
        }
        else
        {
            serverOptions.ServerCertificate = server.Certificate;
        }

        var clientOptions = new SslClientAuthenticationOptions
        {
            TargetHost = "networktester-peer",
            EnabledSslProtocols = protocols,
            CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
            RemoteCertificateValidationCallback = (_, certificate, _, _) => Pin(certificate) == server.Pin,
        };
        if (client.Context is not null)
        {
            clientOptions.ClientCertificateContext = client.Context;
        }
        else
        {
            clientOptions.ClientCertificates = [client.Certificate];
        }

        var stopwatch = Stopwatch.StartNew();
        var serverTask = serverStream.AuthenticateAsServerAsync(serverOptions, timeout.Token);
        var clientTask = clientStream.AuthenticateAsClientAsync(clientOptions, timeout.Token);
        try
        {
            var first = await Task.WhenAny(serverTask, clientTask);
            if (first.IsFaulted || first.IsCanceled)
            {
                // One side gave up: close the TCP connection so the other side fails now, not at the 5 s timeout.
                clientSocket.Close();
                serverSocket.Close();
            }

            await Task.WhenAll(serverTask, clientTask);
        }
        catch (Exception ex) when (ex is AuthenticationException or IOException or OperationCanceledException or Win32Exception or CryptographicException)
        {
            return new TlsOutcome(false, string.Empty, string.Empty, 0, false, false, Describe(serverTask, clientTask, ex));
        }

        var elapsed = stopwatch.Elapsed.TotalMilliseconds;
        var protocol = serverStream.SslProtocol.ToString();
        var suite = serverStream.NegotiatedCipherSuite.ToString();

        // TLS 1.3 may request the client certificate post-handshake (G4): exchange a byte each way first.
        try
        {
            await clientStream.WriteAsync(new byte[] { 1 }, timeout.Token);
            var buffer = new byte[1];
            await serverStream.ReadExactlyAsync(buffer, timeout.Token);
            await serverStream.WriteAsync(buffer, timeout.Token);
            await clientStream.ReadExactlyAsync(buffer, timeout.Token);
        }
        catch (Exception ex) when (ex is AuthenticationException or IOException or OperationCanceledException or Win32Exception or CryptographicException)
        {
            return new TlsOutcome(false, protocol, suite, elapsed, false, false, $"post-handshake: {ex.GetType().Name}: {ex.Message}");
        }

        return new TlsOutcome(
            true,
            protocol,
            suite,
            elapsed,
            Pin(serverStream.RemoteCertificate) == client.Pin,
            Pin(clientStream.RemoteCertificate) == server.Pin,
            string.Empty);
    }

    private static string? Pin(X509Certificate? certificate) =>
        certificate is null ? null : Convert.ToHexString(SHA256.HashData(certificate.GetRawCertData()));

    private static string Describe(Task server, Task client, Exception fallback)
    {
        static string Of(Task task, string side)
        {
            if (task.Exception?.InnerException is not { } ex)
            {
                return $"{side}: {(task.IsCanceled ? "cancelled" : "ok")}";
            }

            var inner = ex.InnerException is Win32Exception win32 ? $" (inner Win32 0x{win32.NativeErrorCode:X8}: {win32.Message})" : ex.InnerException is null ? string.Empty : $" (inner {ex.InnerException.GetType().Name}: {ex.InnerException.Message})";
            return $"{side}: {ex.GetType().Name}: {ex.Message}{inner}";
        }

        var text = $"{Of(server, "server")}; {Of(client, "client")}";
        return server.IsFaulted || client.IsFaulted || server.IsCanceled || client.IsCanceled ? text : fallback.Message;
    }
}
