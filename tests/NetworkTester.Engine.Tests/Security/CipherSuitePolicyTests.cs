using System.Net.Security;
using System.Security.Authentication;
using NetworkTester.Engine.Security;

namespace NetworkTester.Engine.Tests.Security;

public sealed class CipherSuitePolicyTests
{
    [Theory]
    [InlineData(TlsCipherSuite.TLS_ECDHE_RSA_WITH_AES_128_CBC_SHA256)]
    [InlineData(TlsCipherSuite.TLS_RSA_WITH_AES_256_GCM_SHA384)]
    [InlineData(TlsCipherSuite.TLS_ECDHE_ECDSA_WITH_CHACHA20_POLY1305_SHA256)]
    public void CipherSuitePolicy_Tls12NonGcmSuite_IsNotAllowed(TlsCipherSuite suite)
    {
        CipherSuitePolicy.IsAllowed(SslProtocols.Tls12, suite).Should().BeFalse();
    }

    [Theory]
    [InlineData(TlsCipherSuite.TLS_ECDHE_ECDSA_WITH_AES_256_GCM_SHA384)]
    [InlineData(TlsCipherSuite.TLS_ECDHE_RSA_WITH_AES_128_GCM_SHA256)]
    public void CipherSuitePolicy_Tls12EcdheGcm_IsAllowed(TlsCipherSuite suite)
    {
        CipherSuitePolicy.IsAllowed(SslProtocols.Tls12, suite).Should().BeTrue();
    }

    [Theory]
    [InlineData(TlsCipherSuite.TLS_AES_256_GCM_SHA384)]
    [InlineData(TlsCipherSuite.TLS_CHACHA20_POLY1305_SHA256)]
    public void CipherSuitePolicy_Tls13AnySuite_IsAllowed(TlsCipherSuite suite)
    {
        CipherSuitePolicy.IsAllowed(SslProtocols.Tls13, suite).Should().BeTrue();
    }
}
