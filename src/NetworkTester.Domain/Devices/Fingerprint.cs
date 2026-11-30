using System.Security.Cryptography;

namespace NetworkTester.Domain.Devices;

/// <summary>
/// SHA-256 of a certificate's DER bytes, compared by value (PRP 02 G3). <c>default</c> is empty.
/// </summary>
public readonly record struct Fingerprint
{
    public const int Length = 32;

    private const int ShortFormBytes = 6;
    private const int ShortFormGroupChars = 4;
    private const char ShortFormSeparator = '-';

    private readonly byte[]? _bytes;

    public Fingerprint(ReadOnlySpan<byte> sha256)
    {
        if (sha256.Length != Length)
        {
            throw new ArgumentException($"A fingerprint is exactly {Length} bytes.", nameof(sha256));
        }

        _bytes = sha256.ToArray();
    }

    public bool IsEmpty => _bytes is null;

    public ReadOnlySpan<byte> Bytes => _bytes;

    /// <summary>First six bytes, upper hex, groups of four: "9C11-07D2-A4E8". Empty when <see cref="IsEmpty"/>.</summary>
    public string ShortForm
    {
        get
        {
            if (_bytes is null)
            {
                return string.Empty;
            }

            var hex = Convert.ToHexString(_bytes, 0, ShortFormBytes);
            return string.Join(ShortFormSeparator, hex.Chunk(ShortFormGroupChars).Select(group => new string(group)));
        }
    }

    public static Fingerprint FromCertificateDer(ReadOnlySpan<byte> certificateDer)
    {
        if (certificateDer.IsEmpty)
        {
            throw new ArgumentException("The certificate has no bytes.", nameof(certificateDer));
        }

        return new(SHA256.HashData(certificateDer));
    }

    /// <summary>Parses 64 hex characters (any case); throws <see cref="FormatException"/> otherwise.</summary>
    public static Fingerprint FromHex(string hex)
    {
        ArgumentNullException.ThrowIfNull(hex);
        if (hex.Length != Length * 2)
        {
            throw new FormatException($"A fingerprint is {Length * 2} hex characters, not {hex.Length}.");
        }

        return new(Convert.FromHexString(hex));
    }

    /// <summary>64 upper-case hex characters (the stored form). Empty when <see cref="IsEmpty"/>.</summary>
    public string ToHex() => _bytes is null ? string.Empty : Convert.ToHexString(_bytes);

    public bool Equals(Fingerprint other) => Bytes.SequenceEqual(other.Bytes);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.AddBytes(Bytes);
        return hash.ToHashCode();
    }

    public override string ToString() => ShortForm;
}
