using System.Numerics;
using Org.BouncyCastle.Math.EC.Rfc7748;

namespace NetworkTester.Spike.Proofs.CPace;

/// <summary>
/// Candidate A: BouncyCastle.Cryptography (MIT). <see cref="X25519.ScalarMult(ReadOnlySpan{byte}, ReadOnlySpan{byte}, Span{byte})"/>
/// is the RFC 7748 Montgomery ladder on an arbitrary u; Elligator2 is written here over BouncyCastle's
/// constant-time <see cref="X25519Field"/> (fixed-sequence arithmetic, branch-free Legendre exponentiation over a
/// public exponent).
/// </summary>
internal sealed class BouncyCastleX25519 : IX25519Candidate
{
    private const int CurveA = 486662;
    private const int CurveAHalf = 243331;

    // (p - 1) / 2 for p = 2^255 - 19: a public constant, so branching on its bits leaks nothing.
    private static readonly BigInteger s_legendreExponent = ((BigInteger.One << 255) - 19 - 1) / 2;

    public string Name => "A: BouncyCastle.Cryptography 2.6.2 (X25519 + X25519Field)";

    public string Licence => "MIT";

    public string Maintenance => "Legion of the Bouncy Castle; 2.x line released regularly on nuget.org (2.6.2, 2.7.0 available)";

    public string NativeFiles => "none (managed BouncyCastle.Cryptography.dll, about 6 MB)";

    public string ConstantTime => "X25519 ladder and X25519Field are constant-time by design; the Elligator2 glue here uses only fixed-sequence field operations";

    public byte[] ScalarMult(ReadOnlySpan<byte> scalar, ReadOnlySpan<byte> u)
    {
        var result = new byte[32];
        X25519.ScalarMult(scalar, u, result);
        return result;
    }

    public byte[] Elligator2(ReadOnlySpan<byte> fieldElement)
    {
        Span<byte> masked = stackalloc byte[32];
        fieldElement.CopyTo(masked);
        masked[31] &= 0x7F;

        var r = X25519Field.Create();
        X25519Field.Decode(masked, r);

        // v = -A / (1 + Z r^2), Z = 2 (inverse of 0 is 0, as inv0 in RFC 9380)
        var t = X25519Field.Create();
        X25519Field.Sqr(r, t);
        X25519Field.Mul(t, 2, t);
        X25519Field.AddOne(t);
        X25519Field.Carry(t);
        var v = X25519Field.Create();
        X25519Field.Inv(t, v);
        X25519Field.Mul(v, CurveA, v);
        X25519Field.Negate(v, v);
        X25519Field.Carry(v);

        // epsilon = (v^3 + A v^2 + v)^((p-1)/2) = (v * (v^2 + A v + 1))^((p-1)/2)
        var s = X25519Field.Create();
        var av = X25519Field.Create();
        X25519Field.Sqr(v, s);
        X25519Field.Mul(v, CurveA, av);
        X25519Field.Add(s, av, s);
        X25519Field.AddOne(s);
        X25519Field.Carry(s);
        X25519Field.Mul(s, v, s);
        var epsilon = Pow(s, s_legendreExponent);

        // x = epsilon * v - (1 - epsilon) * A / 2
        var x = X25519Field.Create();
        X25519Field.Mul(epsilon, v, x);
        var oneMinusEpsilon = X25519Field.Create();
        X25519Field.One(oneMinusEpsilon);
        X25519Field.Sub(oneMinusEpsilon, epsilon, oneMinusEpsilon);
        X25519Field.Carry(oneMinusEpsilon);
        X25519Field.Mul(oneMinusEpsilon, CurveAHalf, oneMinusEpsilon);
        X25519Field.Sub(x, oneMinusEpsilon, x);
        X25519Field.Carry(x);
        X25519Field.Normalize(x);

        var encoded = new byte[32];
        X25519Field.Encode(x, encoded);
        return encoded;
    }

    private static int[] Pow(int[] value, BigInteger exponent)
    {
        var result = X25519Field.Create();
        X25519Field.One(result);
        for (var bit = (int)exponent.GetBitLength() - 1; bit >= 0; bit--)
        {
            X25519Field.Sqr(result, result);
            if (!(exponent >> bit).IsEven)
            {
                X25519Field.Mul(result, value, result);
            }
        }

        return result;
    }
}
