using System.Globalization;
using System.Net.Security;
using System.Security.Authentication;
using NetworkTester.Spike.Reporting;

namespace NetworkTester.Spike.Proofs;

/// <summary>
/// tls: loopback mutual TLS with pinned self-signed certificates (G4, G5), ECDSA P-256 first, RSA 2048 second; the
/// default Tls13|Tls12 handshake, a forced TLS 1.2 handshake (G3) and whether <see cref="CipherSuitesPolicy"/> exists.
/// Cross-machine pairs need two PCs and are run with the published spike.
/// </summary>
internal sealed class TlsProof : IProof
{
    private const int TimedHandshakes = 20;

    // Windows Server 2022 (20348) is the first SChannel build with TLS 1.3; Windows 11 starts at 22000 (G4).
    private const int FirstBuildWithTls13 = 20348;

    public static readonly string[] AllowedSuites =
    [
        "TLS_AES_128_GCM_SHA256", "TLS_AES_256_GCM_SHA384", "TLS_CHACHA20_POLY1305_SHA256",
        "TLS_ECDHE_ECDSA_WITH_AES_128_GCM_SHA256", "TLS_ECDHE_ECDSA_WITH_AES_256_GCM_SHA384",
        "TLS_ECDHE_RSA_WITH_AES_128_GCM_SHA256", "TLS_ECDHE_RSA_WITH_AES_256_GCM_SHA384",
    ];

    public string Name => "tls";

    public bool Interactive => false;

    public async Task<ProofResult> RunAsync(SpikeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var result = new ProofResult(Name, options.Label);
        result.Measure("CipherSuitesPolicy on this OS", CipherSuitesPolicySupport());
        var tls13 = false;
        var suitesAllowed = true;
        var anyWorked = false;
        foreach (var rsa in new[] { false, true })
        {
            var algorithm = rsa ? "RSA 2048" : "ECDSA P-256";
            var worked = false;
            foreach (var strategy in CertificateFactory.Strategies)
            {
                using var server = CertificateFactory.Create(strategy, rsa, "NetworkTester-Spike-tls");
                using var client = CertificateFactory.Create(strategy, rsa, "NetworkTester-Spike-tls");
                var outcome = await TlsHandshake.RunAsync(server, client, SslProtocols.Tls13 | SslProtocols.Tls12, cancellationToken);
                if (!outcome.Succeeded)
                {
                    result.Measure($"{algorithm}, strategy {strategy}", $"failed: {outcome.Error}");
                    continue;
                }

                var timings = new List<double>();
                var failedTimed = 0;
                for (var i = 0; i < TimedHandshakes; i++)
                {
                    var timed = await TlsHandshake.RunAsync(server, client, SslProtocols.Tls13 | SslProtocols.Tls12, cancellationToken);
                    if (timed.Succeeded)
                    {
                        timings.Add(timed.HandshakeMs);
                    }
                    else
                    {
                        failedTimed++;
                    }
                }

                timings.Sort();
                var tls12 = await TlsHandshake.RunAsync(server, client, SslProtocols.Tls12, cancellationToken);
                result.Measure($"{algorithm}: first working strategy", CertificateFactory.Describe(strategy));
                result.Measure($"{algorithm}: Tls13|Tls12 -> protocol / suite", $"{outcome.Protocol} / {outcome.CipherSuite}");
                result.Measure($"{algorithm}: handshake ms median / max of {TimedHandshakes}", timings.Count == 0
                    ? $"all {TimedHandshakes} failed"
                    : string.Create(CultureInfo.InvariantCulture, $"{timings[timings.Count / 2]:0.00} / {timings[^1]:0.00}, {failedTimed} failed of {TimedHandshakes}"));
                result.Measure($"{algorithm}: server saw client cert / client saw server cert", $"{outcome.ServerSawClientCertificate} / {outcome.ClientSawServerCertificate}");
                result.Measure($"{algorithm}: Tls12 only -> protocol / suite", tls12.Succeeded ? $"{tls12.Protocol} / {tls12.CipherSuite}" : $"failed: {tls12.Error}");
                tls13 |= outcome.Protocol == nameof(SslProtocols.Tls13);
                suitesAllowed &= AllowedSuites.Contains(outcome.CipherSuite) && (!tls12.Succeeded || AllowedSuites.Contains(tls12.CipherSuite));
                result.Check($"MutualTls_{(rsa ? "Rsa" : "Ecdsa")}_BothSidesSeePinnedCertificate",
                    outcome.ServerSawClientCertificate && outcome.ClientSawServerCertificate, $"{outcome.Protocol}, {outcome.CipherSuite}");
                worked = true;
                break;
            }

            anyWorked |= worked;
            if (!worked)
            {
                result.Note($"{algorithm}: no strategy completed a mutual-TLS handshake on loopback.");
            }
        }

        var tls13Expected = Environment.OSVersion.Version.Build >= FirstBuildWithTls13;
        result.Check("Tls13_NegotiatedOnThisBuild", tls13, $"build {EnvironmentInfo.OsBuild}, TLS 1.3 {(tls13Expected ? "expected" : "not expected")} (Server 2022 / Win 11 and later)");
        result.Check("NegotiatedSuites_AreEcdheAesGcmOrTls13", suitesAllowed, "default and forced TLS 1.2 handshakes");
        result.Note("The spike's TLS is loopback only: it has no two-PC mode, so cross-machine pairs (Win 10 <-> Win 11, Server builds) are measured by PRP 07's first real pairing.");
        result.Decide(anyWorked && suitesAllowed && (tls13 || !tls13Expected), Verdict(anyWorked, suitesAllowed, tls13, tls13Expected));
        return result;
    }

    private static string Verdict(bool anyWorked, bool suitesAllowed, bool tls13, bool tls13Expected)
    {
        if (!anyWorked)
        {
            return "No strategy completed a mutual-TLS handshake on loopback: see the identity proof; PRP 07 is blocked until one works.";
        }

        if (!suitesAllowed)
        {
            return "A negotiated suite is outside the allowed list (ECDHE + AES-GCM for TLS 1.2): PRP 07 must abort such connections after the handshake (CipherSuitesPolicy is unavailable on Windows).";
        }

        if (tls13)
        {
            return "TLS 1.3 negotiated on this build; a forced TLS 1.2 handshake picks ECDHE + AES-GCM. PRP 07 checks NegotiatedCipherSuite after every handshake and aborts on any suite outside the allowed list (CipherSuitesPolicy is unavailable on Windows).";
        }

        return tls13Expected
            ? "TLS 1.3 was not negotiated although this build should offer it (Server 2022 / Win 11 and later): check the OS TLS policy; PRP 07 accepts TLS 1.2 ECDHE + AES-GCM only."
            : "TLS 1.2 with ECDHE + AES-GCM on a build without TLS 1.3 in SChannel, as expected: PRP 07 accepts TLS 1.2 ECDHE + AES-GCM only on such builds.";
    }

    private static string CipherSuitesPolicySupport()
    {
        try
        {
#pragma warning disable CA1416 // the point of this probe is to record that Windows does not support it (G3)
            _ = new CipherSuitesPolicy([TlsCipherSuite.TLS_AES_128_GCM_SHA256]);
#pragma warning restore CA1416
            return "constructible (unexpected on Windows)";
        }
        catch (PlatformNotSupportedException ex)
        {
            return $"PlatformNotSupportedException: {ex.Message}";
        }
    }
}
