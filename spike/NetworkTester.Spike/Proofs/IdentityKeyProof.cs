using System.Diagnostics;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Win32;
using NetworkTester.Spike.Measurement;
using NetworkTester.Spike.Reporting;

namespace NetworkTester.Spike.Proofs;

/// <summary>
/// identity: ECDSA P-256 key + self-signed certificate, PKCS#8 under DPAPI CurrentUser (with and without per-PC
/// entropy, G2) in <c>spike-results\identity*.key</c>; then every G1 strategy against SChannel as server AND client,
/// with a snapshot of the key stores before, during and after, and after the process is killed mid-run.
/// </summary>
internal sealed class IdentityKeyProof : IProof
{
    public const string KillChildCommand = "identity-kill-child";
    private const string KeyPrefix = "NetworkTester-Spike-identity";

    public string Name => "identity";

    public bool Interactive => false;

    public static byte[] MachineEntropy()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
        var guid = key?.GetValue("MachineGuid") as string ?? throw new InvalidOperationException("MachineGuid is not readable.");
        return SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("NetworkTester-identity-v1|" + guid));
    }

    /// <summary>Child side of the kill test: hold a strategy's key in SChannel, say READY, wait to be killed.</summary>
    public static int RunKillChild(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var strategy = args.Length > 1 ? args[1] : "d";
        using var server = CertificateFactory.Create(strategy, rsa: false, KeyPrefix + "-kill");
        using var client = CertificateFactory.Create(strategy, rsa: false, KeyPrefix + "-kill");
        var outcome = TlsHandshake.RunAsync(server, client, SslProtocols.Tls13 | SslProtocols.Tls12, CancellationToken.None).GetAwaiter().GetResult();
        Console.WriteLine($"READY {outcome.Succeeded} {server.KeyName ?? "-"} {client.KeyName ?? "-"}");
        Console.Out.Flush();
        Console.ReadLine();
        return 0;
    }

    public async Task<ProofResult> RunAsync(SpikeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var result = new ProofResult(Name, options.Label);
        ProveDpapi(result, options.OutputDirectory);

        string? chosen = null;
        foreach (var strategy in CertificateFactory.Strategies)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var description = CertificateFactory.Describe(strategy);
            var before = KeyStoreSnapshot.Take();
            TlsOutcome outcome;
            IReadOnlyList<string> during;
            using (var server = CertificateFactory.Create(strategy, rsa: false, KeyPrefix))
            using (var client = CertificateFactory.Create(strategy, rsa: false, KeyPrefix))
            {
                outcome = await TlsHandshake.RunAsync(server, client, SslProtocols.Tls13 | SslProtocols.Tls12, cancellationToken);
                during = KeyStoreSnapshot.Take().AddedSince(before);
            }

            // CNG/CAPI may delete a non-persisted key file on the finaliser thread; give it a collection first.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            var after = KeyStoreSnapshot.Take().AddedSince(before);
            result.Measure($"{description}: SChannel server + client", outcome.Succeeded ? $"works ({outcome.Protocol}, {outcome.CipherSuite})" : $"fails: {outcome.Error}");
            result.Measure($"{description}: new entries while alive", during.Count == 0 ? "none" : string.Join("; ", during));
            result.Measure($"{description}: entries left after dispose", after.Count == 0 ? "none" : string.Join("; ", after));
            foreach (var path in during)
            {
                result.FilesWrittenOutside.Add($"{strategy}: {path} (while alive{(after.Contains(path) ? ", LEFT after dispose" : ", removed on dispose")})");
            }

            var killLeft = "not run (strategy failed)";
            if (outcome.Succeeded)
            {
                killLeft = await KillTestAsync(strategy, result, cancellationToken);
            }

            result.Measure($"{description}: after a kill mid-run", killLeft);
            if (outcome.Succeeded && chosen is null && after.Count == 0 && killLeft.StartsWith("none", StringComparison.Ordinal))
            {
                chosen = strategy;
            }
        }

        result.Measure("Decision for PRP 07", chosen is null ? "no strategy works without leaving a trace" : CertificateFactory.Describe(chosen));
        result.Decide(chosen is not null, chosen is null
            ? "No strategy works with SChannel and leaves nothing outside the folder: §8 Q1 goes to the user with the measured footprint."
            : $"{CertificateFactory.Describe(chosen)} works with SChannel as server and client and leaves nothing outside the folder after a normal exit or a kill.");
        return result;
    }

    private static void ProveDpapi(ProofResult result, string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var certificate = CertificateFactory.Request(key).CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
        var pkcs8 = key.ExportPkcs8PrivateKey();
        var entropy = MachineEntropy();
        var plain = ProtectedData.Protect(pkcs8, null, DataProtectionScope.CurrentUser);
        var bound = ProtectedData.Protect(pkcs8, entropy, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(Path.Combine(outputDirectory, "identity.key"), plain);
        File.WriteAllBytes(Path.Combine(outputDirectory, "identity-entropy.key"), bound);

        var back = ProtectedData.Unprotect(File.ReadAllBytes(Path.Combine(outputDirectory, "identity.key")), null, DataProtectionScope.CurrentUser);
        var backBound = ProtectedData.Unprotect(File.ReadAllBytes(Path.Combine(outputDirectory, "identity-entropy.key")), entropy, DataProtectionScope.CurrentUser);
        result.Check("Roundtrip_DpapiCurrentUser_DecryptsSameBytes",
            back.AsSpan().SequenceEqual(pkcs8) && backBound.AsSpan().SequenceEqual(pkcs8), $"PKCS#8 {pkcs8.Length} B, blob {plain.Length} B (no entropy) / {bound.Length} B (entropy)");

        string wrongEntropy;
        try
        {
            ProtectedData.Unprotect(bound, SHA256.HashData("another PC"u8), DataProtectionScope.CurrentUser);
            wrongEntropy = "DECRYPTED (entropy not enforced)";
        }
        catch (CryptographicException ex)
        {
            wrongEntropy = $"{ex.GetType().Name} (HResult 0x{ex.HResult:X8}): {ex.Message}";
        }

        result.Measure("DPAPI blob with another PC's entropy", wrongEntropy);
        result.Check("Dpapi_WrongEntropy_FailsCleanly", wrongEntropy.StartsWith(nameof(CryptographicException), StringComparison.Ordinal), wrongEntropy);

        using var loaded = ECDsa.Create();
        loaded.ImportPkcs8PrivateKey(back, out _);
        var signature = loaded.SignData("probe"u8, HashAlgorithmName.SHA256);
        using var publicKey = certificate.GetECDsaPublicKey()!;
        result.Check("Pkcs8_LoadedBack_SignsForTheCertificate", publicKey.VerifyData("probe"u8, signature, HashAlgorithmName.SHA256), "ECDsa.ImportPkcs8PrivateKey");
        result.Note("identity.key and identity-entropy.key stay in spike-results for the identity-copy proof (second user / second PC).");
        CryptographicOperations.ZeroMemory(pkcs8);
        CryptographicOperations.ZeroMemory(back);
        CryptographicOperations.ZeroMemory(backBound);
    }

    private static async Task<string> KillTestAsync(string strategy, ProofResult result, CancellationToken cancellationToken)
    {
        var before = KeyStoreSnapshot.Take();
        var start = new ProcessStartInfo(Environment.ProcessPath!, [KillChildCommand, strategy])
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var child = Process.Start(start) ?? throw new InvalidOperationException("The kill-test child did not start.");
        var line = await child.StandardOutput.ReadLineAsync(cancellationToken) ?? string.Empty;
        var during = KeyStoreSnapshot.Take().AddedSince(before);

        // TerminateProcess, not Environment.FailFast: FailFast writes a Windows Error Reporting record and an
        // Application event, which would themselves be residue outside the folder.
        child.Kill();
        await child.WaitForExitAsync(cancellationToken);
        var after = KeyStoreSnapshot.Take().AddedSince(before);
        if (after.Count == 0)
        {
            return $"none (child: {line}; {during.Count} entries while alive)";
        }

        var cleaned = CleanUp(line);
        var afterCleanup = KeyStoreSnapshot.Take().AddedSince(before);
        foreach (var path in after)
        {
            result.FilesWrittenOutside.Add($"{strategy} kill test: {path} (left by a killed process{(afterCleanup.Contains(path) ? ", NOT removed by cleanup" : ", removed by next-start cleanup by name")})");
        }

        return $"{after.Count} left: {string.Join("; ", after)}; next-start cleanup by key name: {cleaned}; left after cleanup: {afterCleanup.Count}";
    }

    private static string CleanUp(string readyLine)
    {
        var parts = readyLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var names = parts.Skip(2).Where(n => n != "-").ToList();
        var outcomes = new List<string>();
        foreach (var name in names)
        {
            try
            {
                if (CngKey.Exists(name, CngProvider.MicrosoftSoftwareKeyStorageProvider))
                {
                    using var key = CngKey.Open(name, CngProvider.MicrosoftSoftwareKeyStorageProvider);
                    key.Delete();
                    outcomes.Add("deleted");
                }
                else
                {
                    outcomes.Add("not found by name");
                }
            }
            catch (CryptographicException ex)
            {
                outcomes.Add($"{ex.GetType().Name}: {ex.Message}");
            }
        }

        return outcomes.Count == 0 ? "no key name known" : string.Join(", ", outcomes);
    }
}
