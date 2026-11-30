using System.Buffers.Binary;
using System.Security.Cryptography;
using NetworkTester.Domain.Devices;

namespace NetworkTester.Engine.Security;

/// <summary>
/// The inner (DPAPI-protected) blob of <c>data\identity.key</c> (PRP 07 § 5): version 1 ‖ deviceId (16 B, big-endian)
/// ‖ u16 BE PKCS#8 length ‖ PKCS#8 ‖ u16 BE certificate length ‖ certificate DER.
/// </summary>
internal static class IdentityBlob
{
    public const byte Version = 1;

    private const int GuidBytes = 16;
    private const int LengthBytes = 2;

    /// <summary>The caller zeroes the result once it is saved.</summary>
    public static byte[] Write(DeviceId id, ReadOnlySpan<byte> pkcs8, ReadOnlySpan<byte> certificateDer)
    {
        if (pkcs8.IsEmpty || pkcs8.Length > ushort.MaxValue || certificateDer.IsEmpty || certificateDer.Length > ushort.MaxValue)
        {
            throw new ArgumentException("The key and the certificate must each be 1 to 65,535 bytes.");
        }

        var blob = new byte[1 + GuidBytes + LengthBytes + pkcs8.Length + LengthBytes + certificateDer.Length];
        var span = blob.AsSpan();
        span[0] = Version;
        id.Value.TryWriteBytes(span.Slice(1, GuidBytes), bigEndian: true, out _);
        var offset = 1 + GuidBytes;
        BinaryPrimitives.WriteUInt16BigEndian(span[offset..], (ushort)pkcs8.Length);
        offset += LengthBytes;
        pkcs8.CopyTo(span[offset..]);
        offset += pkcs8.Length;
        BinaryPrimitives.WriteUInt16BigEndian(span[offset..], (ushort)certificateDer.Length);
        offset += LengthBytes;
        certificateDer.CopyTo(span[offset..]);
        return blob;
    }

    /// <summary>
    /// <see cref="FormatException"/> for a wrong version, an empty id or lengths that do not add up. The returned
    /// PKCS#8 is the caller's to zero.
    /// </summary>
    public static (DeviceId Id, byte[] Pkcs8, byte[] CertificateDer) Parse(ReadOnlySpan<byte> blob)
    {
        if (blob.Length < 1 + GuidBytes + LengthBytes || blob[0] != Version)
        {
            throw new FormatException("The identity blob has an unknown version or is too short.");
        }

        var id = new DeviceId(new Guid(blob.Slice(1, GuidBytes), bigEndian: true));
        if (id.Value == Guid.Empty)
        {
            throw new FormatException("The identity blob has no device id.");
        }

        var rest = blob[(1 + GuidBytes)..];
        var pkcs8 = ReadPart(ref rest);
        try
        {
            var der = ReadPart(ref rest);
            if (!rest.IsEmpty)
            {
                throw new FormatException("The identity blob has trailing bytes.");
            }

            return (id, pkcs8, der);
        }
        catch
        {
            CryptographicOperations.ZeroMemory(pkcs8);
            throw;
        }
    }

    private static byte[] ReadPart(ref ReadOnlySpan<byte> rest)
    {
        if (rest.Length < LengthBytes)
        {
            throw new FormatException("The identity blob is truncated.");
        }

        var length = BinaryPrimitives.ReadUInt16BigEndian(rest);
        if (length == 0 || rest.Length < LengthBytes + length)
        {
            throw new FormatException("The identity blob has a bad length.");
        }

        var part = rest.Slice(LengthBytes, length).ToArray();
        rest = rest[(LengthBytes + length)..];
        return part;
    }
}
