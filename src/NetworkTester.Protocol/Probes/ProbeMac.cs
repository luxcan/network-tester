using System.Buffers.Binary;
using System.Security.Cryptography;

namespace NetworkTester.Protocol.Probes;

/// <summary>
/// Probe and echo MACs (protocol.md P-8.1): HMAC-SHA256 with the session's 32-byte key, truncated to the first
/// 8 bytes, compared in constant time. Allocation-free per call. NOT thread-safe: one instance per send or
/// receive thread (PRP 06 G13).
/// </summary>
public sealed class ProbeMac : IDisposable
{
    public const int KeyLength = 32;
    public const int MacLength = 8;

    private const int ProbeMacCovers = ProbeCodec.OffsetProbeMac;
    private const int EchoMacCovers = ProbeCodec.OffsetEchoMac;
    private const int ResponderBytesLength = 4;
    private const int ResponderTimesLength = 16;
    private const int StreamHelloCovers = 24;

    private readonly IncrementalHash _hmac;
    private bool _disposed;

    /// <summary><see cref="ArgumentException"/> unless the key is 32 bytes; the key is copied into the HMAC only.</summary>
    public ProbeMac(ReadOnlySpan<byte> key)
    {
        if (key.Length != KeyLength)
        {
            throw new ArgumentException($"A MAC key is exactly {KeyLength} bytes.", nameof(key));
        }

        _hmac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, key);
    }

    /// <summary>HMAC over [0..56) with byte 5 bit 0, [28..32) and [40..56) zeroed: the bytes the responder writes.</summary>
    public ulong ComputeProbeMac(ReadOnlySpan<byte> packet)
    {
        RequireHeader(packet.Length, nameof(packet));
        Span<byte> masked = stackalloc byte[ProbeMacCovers];
        packet[..ProbeMacCovers].CopyTo(masked);
        masked[ProbeCodec.OffsetFlags] &= unchecked((byte)~(byte)ProbeFlags.IsReply);
        masked.Slice(ProbeCodec.OffsetTtl, ResponderBytesLength).Clear();
        masked.Slice(ProbeCodec.OffsetTurnaroundNs, ResponderTimesLength).Clear();
        return Hash(masked);
    }

    /// <summary>HMAC over [0..64) as sent by the replier (its fields and the probe MAC included).</summary>
    public ulong ComputeEchoMac(ReadOnlySpan<byte> packet)
    {
        RequireHeader(packet.Length, nameof(packet));
        return Hash(packet[..EchoMacCovers]);
    }

    /// <summary>
    /// The TCP stream hello's MAC (protocol.md P-12.4): HMAC over its first 24 bytes (token, stream index, purpose),
    /// truncated to 8. Added by PRP 09; PRP 10 writes hellos with it.
    /// </summary>
    public ulong ComputeStreamHelloMac(ReadOnlySpan<byte> hello)
    {
        if (hello.Length < StreamHelloCovers)
        {
            throw new ArgumentException($"A stream hello is at least {StreamHelloCovers} bytes.", nameof(hello));
        }

        return Hash(hello[..StreamHelloCovers]);
    }

    public void WriteProbeMac(Span<byte> packet) =>
        BinaryPrimitives.WriteUInt64BigEndian(packet[ProbeCodec.OffsetProbeMac..], ComputeProbeMac(packet));

    public void WriteEchoMac(Span<byte> packet) =>
        BinaryPrimitives.WriteUInt64BigEndian(packet[ProbeCodec.OffsetEchoMac..], ComputeEchoMac(packet));

    public bool VerifyProbeMac(ReadOnlySpan<byte> packet) => Verify(ComputeProbeMac(packet), packet.Slice(ProbeCodec.OffsetProbeMac, MacLength));

    public bool VerifyEchoMac(ReadOnlySpan<byte> packet) => Verify(ComputeEchoMac(packet), packet.Slice(ProbeCodec.OffsetEchoMac, MacLength));

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            _hmac.Dispose();
        }
    }

    private static bool Verify(ulong expected, ReadOnlySpan<byte> actual)
    {
        Span<byte> expectedBytes = stackalloc byte[MacLength];
        BinaryPrimitives.WriteUInt64BigEndian(expectedBytes, expected);
        return CryptographicOperations.FixedTimeEquals(expectedBytes, actual);
    }

    private static void RequireHeader(int length, string parameterName)
    {
        if (length < ProbeCodec.HeaderLength)
        {
            throw new ArgumentException($"A probe is at least {ProbeCodec.HeaderLength} bytes.", parameterName);
        }
    }

    private ulong Hash(ReadOnlySpan<byte> data)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _hmac.AppendData(data);
        Span<byte> full = stackalloc byte[SHA256.HashSizeInBytes];
        _hmac.GetHashAndReset(full);
        return BinaryPrimitives.ReadUInt64BigEndian(full);
    }
}
