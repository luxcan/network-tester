using System.Buffers.Binary;
using System.Security.Cryptography;
using NetworkTester.Engine.Timing;

namespace NetworkTester.Engine.Runners.TcpThroughput;

/// <summary>
/// Fresh pseudo-random throughput payload for every write (FEATURES 2.3.3: never zeros, never a repeated buffer, so VPN
/// compression and WAN dedup cannot inflate the result). Wraps PRP 09's <see cref="Xoshiro256"/> (period 2^256 − 1), about
/// 1 GB/s per core. One instance per stream and per thread; not thread-safe.
/// </summary>
public sealed class PayloadGenerator
{
    private readonly Xoshiro256 _random;

    /// <summary>A fixed seed gives the same bytes every time (tests).</summary>
    public PayloadGenerator(ulong seed) => _random = new Xoshiro256(seed);

    /// <summary>Seeded from the OS's cryptographic generator: every stream draws a different sequence (G11).</summary>
    public static PayloadGenerator CreateRandom()
    {
        Span<byte> seed = stackalloc byte[sizeof(ulong)];
        RandomNumberGenerator.Fill(seed);
        return new PayloadGenerator(BinaryPrimitives.ReadUInt64LittleEndian(seed));
    }

    public void Fill(Span<byte> destination) => _random.Fill(destination);
}
