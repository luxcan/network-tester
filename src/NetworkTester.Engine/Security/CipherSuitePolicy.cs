using System.Net.Security;
using System.Security.Authentication;

namespace NetworkTester.Engine.Security;

/// <summary>
/// P-2 / CLAUDE.md § Security: TLS 1.3 with any suite, or TLS 1.2 with ECDHE + AES-GCM only. Checked after every
/// handshake because <c>CipherSuitesPolicy</c> throws on Windows (G2); a connection outside it is closed silently.
/// </summary>
internal static class CipherSuitePolicy
{
    public const SslProtocols EnabledProtocols = SslProtocols.Tls13 | SslProtocols.Tls12;

    private static readonly HashSet<TlsCipherSuite> s_tls12Allowed =
    [
        TlsCipherSuite.TLS_ECDHE_ECDSA_WITH_AES_128_GCM_SHA256,
        TlsCipherSuite.TLS_ECDHE_ECDSA_WITH_AES_256_GCM_SHA384,
        TlsCipherSuite.TLS_ECDHE_RSA_WITH_AES_128_GCM_SHA256,
        TlsCipherSuite.TLS_ECDHE_RSA_WITH_AES_256_GCM_SHA384,
    ];

    public static bool IsAllowed(SslProtocols protocol, TlsCipherSuite suite) => protocol switch
    {
        SslProtocols.Tls13 => true,
        SslProtocols.Tls12 => s_tls12Allowed.Contains(suite),
        _ => false,
    };

    public static bool IsAllowed(SslStream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return IsAllowed(stream.SslProtocol, stream.NegotiatedCipherSuite);
    }
}
