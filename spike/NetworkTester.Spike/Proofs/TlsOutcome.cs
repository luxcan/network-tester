namespace NetworkTester.Spike.Proofs;

/// <summary>The result of one mutual-TLS handshake on loopback.</summary>
internal sealed record TlsOutcome(
    bool Succeeded,
    string Protocol,
    string CipherSuite,
    double HandshakeMs,
    bool ServerSawClientCertificate,
    bool ClientSawServerCertificate,
    string Error);
