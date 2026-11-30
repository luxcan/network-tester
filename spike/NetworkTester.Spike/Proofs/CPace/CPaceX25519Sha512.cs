using System.Security.Cryptography;
using System.Text;

namespace NetworkTester.Spike.Proofs.CPace;

/// <summary>
/// The CPACE-X25519-SHA512 construction of draft-irtf-cfrg-cpace-21 (sections 6.3, 7.2, 8.1, 8.2, 10.4, 10.6,
/// Appendix A) over a pluggable <see cref="IX25519Candidate"/>. Spike evidence only: PRP 07 re-implements it as
/// <c>Engine.Security.CPaceSession</c> to its own contracts and tests.
/// </summary>
internal sealed class CPaceX25519Sha512(IX25519Candidate group)
{
    public const int HashBlockBytes = 128; // SHA-512 s_in_bytes
    public const int FieldBytes = 32;

    public static readonly byte[] Dsi = "CPace255"u8.ToArray();

    public IX25519Candidate Group { get; } = group;

    public static byte[] PrependLen(ReadOnlySpan<byte> data)
    {
        var output = new List<byte>(data.Length + 3);
        var length = data.Length;
        do
        {
            output.Add(length < 128 ? (byte)length : (byte)((length & 0x7F) | 0x80));
            length >>= 7;
        }
        while (length != 0);

        output.AddRange(data);
        return [.. output];
    }

    public static byte[] LvCat(params byte[][] parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        return [.. parts.SelectMany(p => PrependLen(p))];
    }

    public static bool LexicographicallyLarger(ReadOnlySpan<byte> first, ReadOnlySpan<byte> second)
    {
        var minimum = Math.Min(first.Length, second.Length);
        for (var i = 0; i < minimum; i++)
        {
            if (first[i] != second[i])
            {
                return first[i] > second[i];
            }
        }

        return first.Length > second.Length;
    }

    public static byte[] OCat(byte[] first, byte[] second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        return LexicographicallyLarger(first, second) ? [.. "oc"u8, .. first, .. second] : [.. "oc"u8, .. second, .. first];
    }

    public static byte[] TranscriptIr(byte[] ya, byte[] adA, byte[] yb, byte[] adB) => [.. LvCat(ya, adA), .. LvCat(yb, adB)];

    public static byte[] TranscriptOc(byte[] ya, byte[] adA, byte[] yb, byte[] adB) => OCat(LvCat(ya, adA), LvCat(yb, adB));

    public static int ZeroPadLength(byte[] prs) => Math.Max(0, HashBlockBytes - 1 - PrependLen(prs).Length - PrependLen(Dsi).Length);

    public static byte[] GeneratorString(byte[] prs, byte[] ci, byte[] sid) => LvCat(Dsi, prs, new byte[ZeroPadLength(prs)], ci, sid);

    public static byte[] GeneratorHash(byte[] generatorString) => SHA512.HashData(generatorString)[..FieldBytes];

    /// <summary>decodeUCoordinate(.., 255): clear bit 255.</summary>
    public static byte[] DecodeUCoordinate(byte[] value)
    {
        var copy = (byte[])value.Clone();
        copy[^1] &= 0x7F;
        return copy;
    }

    public byte[] CalculateGenerator(byte[] prs, byte[] ci, byte[] sid) =>
        Group.Elligator2(DecodeUCoordinate(GeneratorHash(GeneratorString(prs, ci, sid))));

    public byte[] PublicShare(byte[] scalar, byte[] generator) => Group.ScalarMult(scalar, generator);

    /// <summary>scalar_mult_vfy: null when the result is the neutral element (the caller MUST abort).</summary>
    public byte[]? ScalarMultVerify(byte[] scalar, byte[] point)
    {
        var k = Group.ScalarMult(scalar, point);
        return CryptographicOperations.FixedTimeEquals(k, new byte[FieldBytes]) ? null : k;
    }

    public static byte[] IskInputIr(byte[] sid, byte[] k, byte[] ya, byte[] adA, byte[] yb, byte[] adB) =>
        [.. LvCat([.. Dsi, .. "_ISK"u8], sid, k), .. TranscriptIr(ya, adA, yb, adB)];

    public static byte[] IskInputOc(byte[] sid, byte[] k, byte[] ya, byte[] adA, byte[] yb, byte[] adB) =>
        [.. LvCat([.. Dsi, .. "_ISK"u8], sid, k), .. TranscriptOc(ya, adA, yb, adB)];

    public static byte[] SidOutput(byte[] transcript) => SHA512.HashData([.. "CPaceSidOutput"u8, .. transcript]);

    /// <summary>Section 10.4: mac_key = H(b"CPaceMac" || sid || ISK).</summary>
    public static byte[] MacKey(byte[] sid, byte[] isk) => SHA512.HashData([.. "CPaceMac"u8, .. sid, .. isk]);

    /// <summary>Section 10.4: T = HMAC-SHA512(mac_key, lv_cat(Y, AD)), 64 bytes (protocol.md P-7 tagA/tagB).</summary>
    public static byte[] Tag(byte[] macKey, byte[] y, byte[] ad) => HMACSHA512.HashData(macKey, LvCat(y, ad));

    public static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);
}
