using System.Runtime.InteropServices;

namespace NetworkTester.Platform.Windows.Interop;

/// <summary>The ncrypt.dll calls that import a PKCS#8 key into a named KSP key (docs/spike-report.md § 3, strategy e′).</summary>
internal static unsafe partial class NCryptNativeMethods
{
    public const uint OverwriteKeyFlag = 0x80;
    public const uint BufferPkcsKeyName = 45;
    public const string Pkcs8PrivateKeyBlob = "PKCS8_PRIVATEKEY";

    [LibraryImport("ncrypt.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int NCryptOpenStorageProvider(out nint provider, string providerName, uint flags);

    [LibraryImport("ncrypt.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int NCryptImportKey(
        nint provider, nint importKey, string blobType, NCryptBufferDesc* parameters, out nint key, byte* data, uint dataLength, uint flags);

    [LibraryImport("ncrypt.dll")]
    public static partial int NCryptFreeObject(nint handle);
}
