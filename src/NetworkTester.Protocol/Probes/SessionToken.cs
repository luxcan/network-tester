using System.Buffers.Binary;
using System.Security.Cryptography;

namespace NetworkTester.Protocol.Probes;

/// <summary>
/// The 16-byte session token of an armed session (protocol.md P-8, P-12), held as two <see cref="ulong"/>s so the
/// probe path never allocates. Equality is constant-time; <see cref="ToString"/> never prints the value.
/// </summary>
public readonly struct SessionToken : IEquatable<SessionToken>
{
    public const int Length = 16;

    private const int HalfLength = 8;

    private readonly ulong _high;
    private readonly ulong _low;

    private SessionToken(ulong high, ulong low)
    {
        _high = high;
        _low = low;
    }

    public bool IsEmpty => (_high | _low) == 0;

    public static SessionToken NewRandom()
    {
        Span<byte> bytes = stackalloc byte[Length];
        RandomNumberGenerator.Fill(bytes);
        return FromBytes(bytes);
    }

    /// <summary><see cref="ArgumentException"/> unless exactly 16 bytes.</summary>
    public static SessionToken FromBytes(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != Length)
        {
            throw new ArgumentException($"A session token is exactly {Length} bytes.", nameof(bytes));
        }

        return new(BinaryPrimitives.ReadUInt64BigEndian(bytes), BinaryPrimitives.ReadUInt64BigEndian(bytes[HalfLength..]));
    }

    public static bool operator ==(SessionToken left, SessionToken right) => left.Equals(right);

    public static bool operator !=(SessionToken left, SessionToken right) => !left.Equals(right);

    public void WriteTo(Span<byte> destination)
    {
        if (destination.Length < Length)
        {
            throw new ArgumentException($"The destination needs {Length} bytes.", nameof(destination));
        }

        BinaryPrimitives.WriteUInt64BigEndian(destination, _high);
        BinaryPrimitives.WriteUInt64BigEndian(destination[HalfLength..], _low);
    }

    /// <summary>The token's bytes for <c>TestAccept.sessionToken</c> (control path only; allocates).</summary>
    public byte[] ToArray()
    {
        var bytes = new byte[Length];
        WriteTo(bytes);
        return bytes;
    }

    /// <summary>No early exit: the time taken never depends on where two tokens differ.</summary>
    public bool Equals(SessionToken other) => ((_high ^ other._high) | (_low ^ other._low)) == 0;

    public override bool Equals(object? obj) => obj is SessionToken other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(_high, _low);

    public override string ToString() => "SessionToken(redacted)";
}
