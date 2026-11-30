using System.Numerics;

namespace NetworkTester.Spike.Proofs.CPace;

/// <summary>
/// The draft's Appendix A.5 Elligator2 (Sage) transcribed over <see cref="BigInteger"/>. NOT constant-time (G15):
/// used only as the field half of candidate B and as a cross-check of candidate A.
/// </summary>
internal static class ReferenceElligator2
{
    private static readonly BigInteger s_p = (BigInteger.One << 255) - 19;
    private static readonly BigInteger s_a = 486662;
    private static readonly BigInteger s_z = 2;

    public static byte[] Map(ReadOnlySpan<byte> fieldElement)
    {
        Span<byte> masked = stackalloc byte[32];
        fieldElement.CopyTo(masked);
        masked[31] &= 0x7F;
        var r = new BigInteger(masked, isUnsigned: true, isBigEndian: false) % s_p;

        var denominator = Mod(1 + (s_z * r * r));
        var v = Mod(-s_a * Inverse(denominator));
        var gv = Mod((v * v * v) + (s_a * v * v) + v);
        var epsilon = BigInteger.ModPow(gv, (s_p - 1) / 2, s_p);
        var x = Mod((epsilon * v) - (Mod(1 - epsilon) * s_a * Inverse(2)));

        var encoded = new byte[32];
        x.TryWriteBytes(encoded, out _, isUnsigned: true, isBigEndian: false);
        return encoded;
    }

    private static BigInteger Inverse(BigInteger value) => BigInteger.ModPow(value, s_p - 2, s_p);

    private static BigInteger Mod(BigInteger value)
    {
        var m = value % s_p;
        return m.Sign < 0 ? m + s_p : m;
    }
}
