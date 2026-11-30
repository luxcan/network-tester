using System.Security.Cryptography;
using NetworkTester.Spike.Reporting;

namespace NetworkTester.Spike.Proofs;

/// <summary>
/// identity-copy (interactive): the same spike folder, with the <c>identity*.key</c> blobs the identity proof wrote,
/// run by a second Windows user or on a second PC. Records how decryption fails, with and without per-PC entropy (G2).
/// The person creates the user and signs in; the spike never does.
/// </summary>
internal sealed class IdentityCopyProof : IProof
{
    public string Name => "identity-copy";

    public bool Interactive => true;

    public Task<ProofResult> RunAsync(SpikeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var result = new ProofResult(Name, options.Label);
        var plain = Path.Combine(options.OutputDirectory, "identity.key");
        var bound = Path.Combine(options.OutputDirectory, "identity-entropy.key");
        if (!File.Exists(plain) || !File.Exists(bound))
        {
            HumanStep.Ask(
                "identity-copy needs the blobs from the identity proof",
                "On the original PC, as the original user, run: NetworkTester.Spike identity --label <placeholder>",
                "Copy the whole spike folder (with spike-results) to the second user's profile or to the second PC.",
                "There, run: NetworkTester.Spike identity-copy --label <placeholder>-OtherUser (or -OtherPC)");
            result.Decide(null, "Not run: spike-results\\identity.key is missing (run the identity proof first, then copy the folder).");
            return Task.FromResult(result);
        }

        var withoutEntropy = TryDecrypt(plain, null);
        var withEntropy = TryDecrypt(bound, IdentityKeyProof.MachineEntropy());
        result.Measure("Decrypt without entropy", withoutEntropy);
        result.Measure("Decrypt with per-PC entropy", withEntropy);
        var bothFail = !withoutEntropy.StartsWith("decrypted", StringComparison.Ordinal) && !withEntropy.StartsWith("decrypted", StringComparison.Ordinal);
        var bothOk = withoutEntropy.StartsWith("decrypted", StringComparison.Ordinal) && withEntropy.StartsWith("decrypted", StringComparison.Ordinal);
        result.Decide(bothOk ? null : bothFail,
            bothOk
                ? "Both blobs decrypt: this is the original user on the original PC, so the copy case was not exercised."
                : bothFail
                    ? "A copied folder fails cleanly with CryptographicException: PRP 07 maps it to KeyLoadResult.NotForThisUser."
                    : "Only the entropy-bound blob fails: DPAPI CurrentUser alone roams; PRP 07 adds the per-PC entropy (§8 Q2).");
        return Task.FromResult(result);
    }

    private static string TryDecrypt(string path, byte[]? entropy)
    {
        try
        {
            var bytes = ProtectedData.Unprotect(File.ReadAllBytes(path), entropy, DataProtectionScope.CurrentUser);
            CryptographicOperations.ZeroMemory(bytes);
            return "decrypted";
        }
        catch (CryptographicException ex)
        {
            return $"{ex.GetType().Name} (HResult 0x{ex.HResult:X8}): {ex.Message}";
        }
    }
}
