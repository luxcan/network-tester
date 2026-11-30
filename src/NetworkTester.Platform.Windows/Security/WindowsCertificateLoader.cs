using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Platform;
using NetworkTester.Platform.Windows.Interop;

namespace NetworkTester.Platform.Windows.Security;

/// <summary>
/// Strategy e′ of docs/spike-report.md § 3: the decrypted PKCS#8 goes into the NAMED Microsoft Software KSP key
/// <c>NetworkTester-&lt;DeviceId&gt;</c> (NCryptImportKey + NCRYPTBUFFER_PKCS_KEY_NAME) and the certificate is bound to
/// it. The certificate never enters a Windows certificate store (G14), and no in-memory key is ever offered to
/// SChannel (each refusal writes Schannel event 36869).
/// </summary>
public sealed class WindowsCertificateLoader : ICertificateLoader
{
    /// <summary>The fixed prefix <c>Remove.cmd</c> (PRP 21) and Remove from this PC (PRP 20) look for.</summary>
    public const string KeyNamePrefix = "NetworkTester-";

    public X509Certificate2 CreateServerCertificate(DeviceId deviceId, ReadOnlySpan<byte> pkcs8PrivateKey, ReadOnlySpan<byte> certificateDer)
    {
        if (pkcs8PrivateKey.IsEmpty || certificateDer.IsEmpty)
        {
            throw new ArgumentException("Both the private key and the certificate are required.");
        }

        var name = KeyName(deviceId);
        Import(name, pkcs8PrivateKey);
        CngKey? key = null;
        try
        {
            key = CngKey.Open(name, CngProvider.MicrosoftSoftwareKeyStorageProvider);
            using var publicOnly = X509CertificateLoader.LoadCertificate(certificateDer);
            using var ecdsa = new ECDsaCng(key);
            return publicOnly.CopyWithPrivateKey(ecdsa);
        }
        catch
        {
            // Never leave a key behind that this start could not bind.
            key?.Delete();
            throw;
        }
        finally
        {
            key?.Dispose();
        }
    }

    public void RemoveLeftoverKey(DeviceId deviceId)
    {
        var name = KeyName(deviceId);
        if (!CngKey.Exists(name, CngProvider.MicrosoftSoftwareKeyStorageProvider))
        {
            return;
        }

        var key = CngKey.Open(name, CngProvider.MicrosoftSoftwareKeyStorageProvider);
        key.Delete();
    }

    internal static string KeyName(DeviceId deviceId) => KeyNamePrefix + deviceId;

    private static unsafe void Import(string name, ReadOnlySpan<byte> pkcs8)
    {
        Check(NCryptNativeMethods.NCryptOpenStorageProvider(out var provider, CngProvider.MicrosoftSoftwareKeyStorageProvider.Provider, 0), "NCryptOpenStorageProvider");
        try
        {
            fixed (char* namePointer = name)
            fixed (byte* data = pkcs8)
            {
                var buffer = new NCryptBuffer
                {
                    Length = (uint)((name.Length + 1) * sizeof(char)),
                    BufferType = NCryptNativeMethods.BufferPkcsKeyName,
                    Buffer = namePointer,
                };
                var descriptor = new NCryptBufferDesc { Version = 0, BufferCount = 1, Buffers = &buffer };
                Check(
                    NCryptNativeMethods.NCryptImportKey(
                        provider, 0, NCryptNativeMethods.Pkcs8PrivateKeyBlob, &descriptor, out var imported, data, (uint)pkcs8.Length, NCryptNativeMethods.OverwriteKeyFlag),
                    "NCryptImportKey");
                Check(NCryptNativeMethods.NCryptFreeObject(imported), "NCryptFreeObject");
            }
        }
        finally
        {
            Check(NCryptNativeMethods.NCryptFreeObject(provider), "NCryptFreeObject");
        }
    }

    private static void Check(int status, string call)
    {
        if (status != 0)
        {
            throw new CryptographicException(string.Create(CultureInfo.InvariantCulture, $"{call} failed: 0x{status:X8}"));
        }
    }
}
