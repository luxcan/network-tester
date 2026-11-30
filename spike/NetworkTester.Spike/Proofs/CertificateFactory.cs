using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace NetworkTester.Spike.Proofs;

/// <summary>
/// G1 strategies for handing SChannel a private key, and G5's certificate shape (EKU serverAuth + clientAuth,
/// KeyUsage DigitalSignature). Strategy ids: a, b, c-a, c-b, d, e, e-import (PRP 01 §4 G1).
/// </summary>
internal static class CertificateFactory
{
    public static readonly string[] Strategies = ["a", "b", "c-a", "c-b", "d", "e", "e-import"];

    public static string Describe(string strategy) => strategy switch
    {
        "a" => "(a) key in memory + CopyWithPrivateKey (ephemeral CNG key)",
        "b" => "(b) PFX round trip with EphemeralKeySet",
        "c-a" => "(c) SslStreamCertificateContext.Create over (a)",
        "c-b" => "(c) SslStreamCertificateContext.Create over (b)",
        "d" => "(d) PFX import with UserKeySet, without PersistKeySet",
        "e" => "(e) named key in the Microsoft Software KSP, deleted on dispose",
        "e-import" => "(e') PKCS#8 imported into a named KSP key (NCryptImportKey), deleted on dispose",
        _ => throw new ArgumentOutOfRangeException(nameof(strategy), strategy, "unknown strategy"),
    };

    public static StrategyCertificate Create(string strategy, bool rsa, string keyNamePrefix)
    {
        switch (strategy)
        {
            case "a":
                return new StrategyCertificate(CreateInMemory(rsa), null, null, null);
            case "b":
                return new StrategyCertificate(Reimport(CreateInMemory(rsa), X509KeyStorageFlags.EphemeralKeySet), null, null, null);
            case "c-a":
                {
                    var certificate = CreateInMemory(rsa);
                    return new StrategyCertificate(certificate, SslStreamCertificateContext.Create(certificate, null, offline: true), null, null);
                }

            case "c-b":
                {
                    var certificate = Reimport(CreateInMemory(rsa), X509KeyStorageFlags.EphemeralKeySet);
                    return new StrategyCertificate(certificate, SslStreamCertificateContext.Create(certificate, null, offline: true), null, null);
                }

            case "d":
                {
                    var certificate = Reimport(CreateInMemory(rsa), X509KeyStorageFlags.UserKeySet);
                    return new StrategyCertificate(certificate, null, KeyNameOf(certificate), null);
                }

            case "e":
                return CreateNamed(rsa, $"{keyNamePrefix}-{(rsa ? "rsa" : "ecdsa")}-{Guid.NewGuid():N}");
            case "e-import":
                return ImportNamed(rsa, $"{keyNamePrefix}-import-{(rsa ? "rsa" : "ecdsa")}-{Guid.NewGuid():N}");
            default:
                throw new ArgumentOutOfRangeException(nameof(strategy), strategy, "unknown strategy");
        }
    }

    public static string? KeyNameOf(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        using var ecdsa = certificate.GetECDsaPrivateKey();
        if (ecdsa is ECDsaCng ecdsaCng)
        {
            return ecdsaCng.Key.KeyName ?? ecdsaCng.Key.UniqueName;
        }

        using var rsa = certificate.GetRSAPrivateKey();
        return rsa is RSACng rsaCng ? rsaCng.Key.KeyName ?? rsaCng.Key.UniqueName : null;
    }

    public static CertificateRequest Request(AsymmetricAlgorithm key)
    {
        var request = key switch
        {
            ECDsa ecdsa => new CertificateRequest("CN=NetworkTester Spike", ecdsa, HashAlgorithmName.SHA256),
            RSA rsa => new CertificateRequest("CN=NetworkTester Spike", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1),
            _ => throw new ArgumentException("ECDsa or RSA only", nameof(key)),
        };
        var usage = key is RSA ? X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment : X509KeyUsageFlags.DigitalSignature;
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(usage, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1"), new Oid("1.3.6.1.5.5.7.3.2")], false));
        return request;
    }

    private static X509Certificate2 CreateInMemory(bool rsa)
    {
        using AsymmetricAlgorithm key = rsa ? RSA.Create(2048) : ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return Request(key).CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
    }

    private static X509Certificate2 Reimport(X509Certificate2 certificate, X509KeyStorageFlags flags)
    {
        using (certificate)
        {
            var pfx = certificate.Export(X509ContentType.Pkcs12);
            try
            {
                return X509CertificateLoader.LoadPkcs12(pfx, null, flags);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(pfx);
            }
        }
    }

    private static StrategyCertificate CreateNamed(bool rsa, string name)
    {
        var parameters = new CngKeyCreationParameters
        {
            Provider = CngProvider.MicrosoftSoftwareKeyStorageProvider,
            KeyCreationOptions = CngKeyCreationOptions.OverwriteExistingKey,
            ExportPolicy = CngExportPolicies.None,
        };
        if (rsa)
        {
            parameters.Parameters.Add(new CngProperty("Length", BitConverter.GetBytes(2048), CngPropertyOptions.None));
        }

        var key = CngKey.Create(rsa ? CngAlgorithm.Rsa : CngAlgorithm.ECDsaP256, name, parameters);
        X509Certificate2 certificate;
        try
        {
            using AsymmetricAlgorithm algorithm = rsa ? new RSACng(key) : new ECDsaCng(key);
            certificate = Request(algorithm).CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
        }
        catch
        {
            // The key is persisted under a fresh name no later run can find: delete it before giving up.
            key.Delete();
            key.Dispose();
            throw;
        }

        return new StrategyCertificate(certificate, null, name, () =>
        {
            key.Delete();
            key.Dispose();
        });
    }

    /// <summary>
    /// What PRP 07 would do with data\identity.key: the PKCS#8 decrypted in memory goes into a NAMED key in the
    /// Microsoft Software KSP (NCryptImportKey + NCRYPTBUFFER_PKCS_KEY_NAME), the existing certificate is bound to it.
    /// </summary>
    private static unsafe StrategyCertificate ImportNamed(bool rsa, string name)
    {
        byte[] pkcs8;
        X509Certificate2 publicOnly;
        using (AsymmetricAlgorithm key = rsa ? RSA.Create(2048) : ECDsa.Create(ECCurve.NamedCurves.nistP256))
        {
            using var withKey = Request(key).CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
            publicOnly = X509CertificateLoader.LoadCertificate(withKey.RawData);
            pkcs8 = key.ExportPkcs8PrivateKey();
        }

        try
        {
            Check(Interop.NativeMethods.NCryptOpenStorageProvider(out var provider, CngProvider.MicrosoftSoftwareKeyStorageProvider.Provider, 0), "NCryptOpenStorageProvider");
            try
            {
                fixed (char* namePointer = name)
                fixed (byte* data = pkcs8)
                {
                    var buffer = new Interop.NCryptBuffer { Length = (uint)((name.Length + 1) * 2), BufferType = Interop.NativeMethods.NCryptBufferPkcsKeyName, Buffer = namePointer };
                    var descriptor = new Interop.NCryptBufferDesc { Version = 0, BufferCount = 1, Buffers = &buffer };
                    Check(Interop.NativeMethods.NCryptImportKey(provider, 0, "PKCS8_PRIVATEKEY", &descriptor, out var imported, data, (uint)pkcs8.Length, Interop.NativeMethods.NCryptOverwriteKeyFlag), "NCryptImportKey");
                    Check(Interop.NativeMethods.NCryptFreeObject(imported), "NCryptFreeObject");
                }
            }
            finally
            {
                Check(Interop.NativeMethods.NCryptFreeObject(provider), "NCryptFreeObject");
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pkcs8);
        }

        CngKey? cngKey = null;
        X509Certificate2 certificate;
        try
        {
            cngKey = CngKey.Open(name, CngProvider.MicrosoftSoftwareKeyStorageProvider);
            using (publicOnly)
            {
                if (rsa)
                {
                    using var algorithm = new RSACng(cngKey);
                    certificate = publicOnly.CopyWithPrivateKey(algorithm);
                }
                else
                {
                    using var algorithm = new ECDsaCng(cngKey);
                    certificate = publicOnly.CopyWithPrivateKey(algorithm);
                }
            }
        }
        catch
        {
            // The imported key is persisted under a fresh name no later run can find: delete it before giving up.
            cngKey?.Delete();
            cngKey?.Dispose();
            throw;
        }

        return new StrategyCertificate(certificate, null, name, () =>
        {
            cngKey.Delete();
            cngKey.Dispose();
        });
    }

    private static void Check(int status, string call)
    {
        if (status != 0)
        {
            throw new CryptographicException($"{call} failed: 0x{status:X8}");
        }
    }
}
