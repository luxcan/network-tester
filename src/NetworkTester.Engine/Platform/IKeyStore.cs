namespace NetworkTester.Engine.Platform;

/// <summary>
/// Reads and writes <c>data\identity.key</c> (contracts.md § 2). On Windows the blob is protected with DPAPI
/// CurrentUser; the plaintext exists only in memory.
/// </summary>
public interface IKeyStore
{
    /// <summary>Never throws for a missing file, a blob of another user or PC, or a corrupt file.</summary>
    KeyLoadResult TryLoad(string path);

    /// <summary>Atomic: writes <c>&lt;path&gt;.tmp</c> in the same folder, then moves it over <paramref name="path"/>.</summary>
    void Save(string path, ReadOnlySpan<byte> plaintextBlob);
}
