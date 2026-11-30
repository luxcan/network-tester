using System.Globalization;
using System.Security.Cryptography;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Platform.Windows.Security;

/// <summary>
/// <c>data\identity.key</c> = "NTK1" ‖ format version 1 ‖ DPAPI(CurrentUser, fixed entropy)(inner blob) (PRP 07 § 5).
/// The plaintext magic tells "another user or PC" apart from "corrupt", which DPAPI reports the same way (G7).
/// Never <see cref="DataProtectionScope.LocalMachine"/>.
/// </summary>
public sealed class DpapiKeyStore : IKeyStore
{
    internal const byte FormatVersion = 1;
    internal const string TemporarySuffix = ".tmp";

    private const int HeaderLength = 5;

    internal static ReadOnlySpan<byte> Magic => "NTK1"u8;

    internal static ReadOnlySpan<byte> Entropy => "NetworkTester.identity.v1"u8;

    public KeyLoadResult TryLoad(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        byte[] file;
        try
        {
            file = File.ReadAllBytes(path);
        }
        catch (FileNotFoundException)
        {
            return new KeyLoadResult.Missing();
        }
        catch (DirectoryNotFoundException)
        {
            return new KeyLoadResult.Missing();
        }

        if (file.Length <= HeaderLength || !file.AsSpan(0, Magic.Length).SequenceEqual(Magic))
        {
            return new KeyLoadResult.Corrupt("The file does not start with the identity key header.");
        }

        if (file[Magic.Length] != FormatVersion)
        {
            return new KeyLoadResult.Corrupt(string.Create(CultureInfo.InvariantCulture, $"Unknown identity key format version {file[Magic.Length]}."));
        }

        try
        {
            return new KeyLoadResult.Loaded(ProtectedData.Unprotect(file[HeaderLength..], Entropy.ToArray(), DataProtectionScope.CurrentUser));
        }
        catch (CryptographicException)
        {
            return new KeyLoadResult.NotForThisUser();
        }
    }

    public void Save(string path, ReadOnlySpan<byte> plaintextBlob)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (plaintextBlob.IsEmpty)
        {
            throw new ArgumentException("The identity blob is empty.", nameof(plaintextBlob));
        }

        var plaintext = plaintextBlob.ToArray();
        byte[] file;
        try
        {
            var protectedBlob = ProtectedData.Protect(plaintext, Entropy.ToArray(), DataProtectionScope.CurrentUser);
            file = [.. Magic, FormatVersion, .. protectedBlob];
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }

        var temporary = path + TemporarySuffix;
        try
        {
            File.WriteAllBytes(temporary, file);
            File.Move(temporary, path, overwrite: true);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }
}
