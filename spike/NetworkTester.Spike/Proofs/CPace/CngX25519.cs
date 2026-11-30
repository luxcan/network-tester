using System.Security.Cryptography;

namespace NetworkTester.Spike.Proofs.CPace;

/// <summary>
/// Candidate B: BCL only. <see cref="ECDiffieHellman"/> over Windows CNG's curve25519, importing the CPace scalar as
/// the private key and the generator (or the peer's share) as the "public key", then
/// <see cref="ECDiffieHellman.DeriveRawSecretAgreement"/>. Elligator2 has no BCL equivalent, so the field half is the
/// non-constant-time <see cref="ReferenceElligator2"/>. Byte order is probed against RFC 7748 section 6.1 first.
/// </summary>
internal sealed class CngX25519 : IX25519Candidate
{
    private static readonly ECCurve s_curve = ECCurve.CreateFromFriendlyName("curve25519");

    public string Name => "B: BCL ECDiffieHellman (CNG curve25519) + DeriveRawSecretAgreement";

    public string Licence => "MIT (.NET runtime)";

    public string Maintenance => "ships with .NET 10 / Windows CNG";

    public string NativeFiles => "none (bcrypt.dll is part of Windows)";

    public string ConstantTime => "CNG ladder presumed constant-time; Elligator2 over BigInteger is NOT (G15)";

    /// <summary>True when CNG wants big-endian scalars and coordinates; decided by <see cref="Probe"/>.</summary>
    public bool? BigEndian { get; private set; }

    public string Probe()
    {
        var notes = new List<string>();
        foreach (var bigEndian in new[] { false, true })
        {
            try
            {
                var result = Multiply(Convert.FromHexString(CPaceVectors.Rfc7748AlicePrivate), Convert.FromHexString(CPaceVectors.Rfc7748Base), bigEndian);
                var matches = result.AsSpan().SequenceEqual(Convert.FromHexString(CPaceVectors.Rfc7748AlicePublic));
                notes.Add($"{(bigEndian ? "big" : "little")}-endian: {(matches ? "matches RFC 7748 6.1" : "wrong value " + Convert.ToHexStringLower(result))}");
                if (matches)
                {
                    BigEndian = bigEndian;
                    break;
                }
            }
            catch (CryptographicException ex)
            {
                notes.Add($"{(bigEndian ? "big" : "little")}-endian: {ex.GetType().Name}: {ex.Message}");
            }
            catch (PlatformNotSupportedException ex)
            {
                notes.Add($"{(bigEndian ? "big" : "little")}-endian: {ex.GetType().Name}: {ex.Message}");
            }
        }

        return string.Join("; ", notes);
    }

    public byte[] ScalarMult(ReadOnlySpan<byte> scalar, ReadOnlySpan<byte> u)
    {
        if (BigEndian is not { } bigEndian)
        {
            throw new InvalidOperationException("No byte order of CNG curve25519 matched RFC 7748.");
        }

        return Multiply(scalar.ToArray(), u.ToArray(), bigEndian);
    }

    public byte[] Elligator2(ReadOnlySpan<byte> fieldElement) => ReferenceElligator2.Map(fieldElement);

    private static byte[] Multiply(byte[] scalar, byte[] u, bool bigEndian)
    {
        var d = Order(scalar, bigEndian);
        var x = Order(u, bigEndian);
        using var own = ECDiffieHellman.Create();
        try
        {
            own.ImportParameters(new ECParameters { Curve = s_curve, D = d });
        }
        catch (CryptographicException)
        {
            // Some builds insist on a public part; CNG recomputes it from D for Montgomery curves.
            own.ImportParameters(new ECParameters { Curve = s_curve, D = d, Q = new ECPoint { X = new byte[32], Y = new byte[32] } });
        }

        using var peer = ECDiffieHellman.Create();
        peer.ImportParameters(new ECParameters { Curve = s_curve, Q = new ECPoint { X = x, Y = new byte[32] } });
        using var peerKey = peer.PublicKey;
        return Order(own.DeriveRawSecretAgreement(peerKey), bigEndian);
    }

    private static byte[] Order(byte[] value, bool bigEndian)
    {
        var copy = (byte[])value.Clone();
        if (bigEndian)
        {
            Array.Reverse(copy);
        }

        return copy;
    }
}
