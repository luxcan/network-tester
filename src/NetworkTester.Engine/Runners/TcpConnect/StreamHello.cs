using System.Buffers.Binary;
using System.Security.Cryptography;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Runners.TcpConnect;

/// <summary>
/// The 32-byte TCP stream hello (protocol.md P-12.4): token(16) ‖ streamIndex(uint32 BE) ‖ purpose(uint32 BE: 1 connect,
/// 2 throughput forward, 3 throughput reverse) ‖ HMAC-SHA256(macKey, first 24 bytes) truncated to 8. PRP 09 parses and
/// verifies; PRP 10 adds the writer (<see cref="Write"/>).
/// </summary>
internal static class StreamHello
{
    public const int Length = 32;
    public const uint PurposeConnect = 1;
    public const uint PurposeThroughputForward = 2;
    public const uint PurposeThroughputReverse = 3;

    private const int IndexOffset = 16;
    private const int PurposeOffset = 20;
    private const int MacOffset = 24;
    private const int MacLength = 8;

    /// <summary>The token, stream index and purpose of a 32-byte hello; false for any other length or an unknown purpose.</summary>
    public static bool TryParse(ReadOnlySpan<byte> hello, out SessionToken token, out uint streamIndex, out uint purpose)
    {
        token = default;
        streamIndex = 0;
        purpose = 0;
        if (hello.Length != Length)
        {
            return false;
        }

        purpose = BinaryPrimitives.ReadUInt32BigEndian(hello[PurposeOffset..]);
        if (purpose is < PurposeConnect or > PurposeThroughputReverse)
        {
            return false;
        }

        token = SessionToken.FromBytes(hello[..SessionToken.Length]);
        streamIndex = BinaryPrimitives.ReadUInt32BigEndian(hello[IndexOffset..]);
        return true;
    }

    /// <summary>PRP 10: the hello the initiator writes first on each throughput stream (P-12.4).</summary>
    public static void Write(Span<byte> destination, SessionToken token, uint streamIndex, uint purpose, ProbeMac mac)
    {
        ArgumentNullException.ThrowIfNull(mac);
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, Length, nameof(destination));
        if (purpose is < PurposeConnect or > PurposeThroughputReverse)
        {
            throw new ArgumentOutOfRangeException(nameof(purpose), purpose, "A stream hello purpose is 1, 2 or 3.");
        }

        var hello = destination[..Length];
        token.WriteTo(hello);
        BinaryPrimitives.WriteUInt32BigEndian(hello[IndexOffset..], streamIndex);
        BinaryPrimitives.WriteUInt32BigEndian(hello[PurposeOffset..], purpose);
        BinaryPrimitives.WriteUInt64BigEndian(hello[MacOffset..], mac.ComputeStreamHelloMac(hello));
    }

    /// <summary>Constant-time check of bytes 24..32 against the session's key.</summary>
    public static bool Verify(ReadOnlySpan<byte> hello, ProbeMac mac)
    {
        ArgumentNullException.ThrowIfNull(mac);
        if (hello.Length != Length)
        {
            return false;
        }

        Span<byte> expected = stackalloc byte[MacLength];
        BinaryPrimitives.WriteUInt64BigEndian(expected, mac.ComputeStreamHelloMac(hello));
        return CryptographicOperations.FixedTimeEquals(expected, hello.Slice(MacOffset, MacLength));
    }
}
