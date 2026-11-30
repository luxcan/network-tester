using System.Buffers.Binary;

namespace NetworkTester.Protocol.Probes;

/// <summary>
/// The binary UDP probe header (protocol.md P-8): 72 bytes, all integers big-endian. Allocation-free; padding
/// after byte 72 is the caller's (random per probe, echoed unchanged).
/// </summary>
public static class ProbeCodec
{
    public const int HeaderLength = 72;
    public const int OffsetMagic = 0;
    public const int OffsetVersion = 4;
    public const int OffsetFlags = 5;
    public const int OffsetType = 6;
    public const int OffsetReserved7 = 7;
    public const int OffsetToken = 8;
    public const int OffsetSeq = 24;
    public const int OffsetTtl = 28;
    public const int OffsetTos = 29;
    public const int OffsetReserved30 = 30;
    public const int OffsetSendNs = 32;
    public const int OffsetTurnaroundNs = 40;
    public const int OffsetResponderReceiveNs = 48;
    public const int OffsetProbeMac = 56;
    public const int OffsetEchoMac = 64;
    public const int OffsetPadding = 72;
    public const byte Version = 1;

    /// <summary>TTL / TOS not available on this OS (bytes 28, 29).</summary>
    public const byte NotAvailable = 0xFF;

    private const int MagicLength = 4;
    private const int ReservedLength = 2;
    private const int MtuAckSizeLength = 4;

    public static ReadOnlySpan<byte> Magic => "NTE1"u8;

    /// <summary>Writes bytes [0..72); the padding is left untouched.</summary>
    public static void Write(Span<byte> destination, in ProbeHeader header)
    {
        RequireHeader(destination.Length, nameof(destination));
        Magic.CopyTo(destination);
        destination[OffsetVersion] = Version;
        destination[OffsetFlags] = (byte)header.Flags;
        destination[OffsetType] = (byte)header.Type;
        destination[OffsetReserved7] = 0;
        header.Token.WriteTo(destination[OffsetToken..]);
        BinaryPrimitives.WriteUInt32BigEndian(destination[OffsetSeq..], header.Seq);
        destination[OffsetTtl] = header.Ttl;
        destination[OffsetTos] = header.Tos;
        destination.Slice(OffsetReserved30, ReservedLength).Clear();
        BinaryPrimitives.WriteInt64BigEndian(destination[OffsetSendNs..], header.SendNs);
        BinaryPrimitives.WriteInt64BigEndian(destination[OffsetTurnaroundNs..], header.TurnaroundNs);
        BinaryPrimitives.WriteInt64BigEndian(destination[OffsetResponderReceiveNs..], header.ResponderReceiveNs);
        BinaryPrimitives.WriteUInt64BigEndian(destination[OffsetProbeMac..], header.ProbeMac);
        BinaryPrimitives.WriteUInt64BigEndian(destination[OffsetEchoMac..], header.EchoMac);
    }

    /// <summary>False when shorter than 72 bytes, the magic or version is wrong, the type is not 1..3, or byte 7 is not 0.</summary>
    public static bool TryRead(ReadOnlySpan<byte> source, out ProbeHeader header)
    {
        if (!TryPeek(source, out var type, out var token))
        {
            header = default;
            return false;
        }

        header = new ProbeHeader(
            (ProbeFlags)source[OffsetFlags],
            type,
            token,
            BinaryPrimitives.ReadUInt32BigEndian(source[OffsetSeq..]),
            source[OffsetTtl],
            source[OffsetTos],
            BinaryPrimitives.ReadInt64BigEndian(source[OffsetSendNs..]),
            BinaryPrimitives.ReadInt64BigEndian(source[OffsetTurnaroundNs..]),
            BinaryPrimitives.ReadInt64BigEndian(source[OffsetResponderReceiveNs..]),
            BinaryPrimitives.ReadUInt64BigEndian(source[OffsetProbeMac..]),
            BinaryPrimitives.ReadUInt64BigEndian(source[OffsetEchoMac..]));
        return true;
    }

    /// <summary>P-12.2's cheap first checks only: length, magic, version, type, reserved byte 7; then the token.</summary>
    public static bool TryPeek(ReadOnlySpan<byte> source, out ProbeType type, out SessionToken token)
    {
        type = default;
        token = default;
        if (source.Length < HeaderLength
            || !source[..MagicLength].SequenceEqual(Magic)
            || source[OffsetVersion] != Version
            || source[OffsetType] is < (byte)ProbeType.Echo or > (byte)ProbeType.MtuAck
            || source[OffsetReserved7] != 0)
        {
            return false;
        }

        type = (ProbeType)source[OffsetType];
        token = SessionToken.FromBytes(source.Slice(OffsetToken, SessionToken.Length));
        return true;
    }

    /// <summary>The responder's in-place answer: sets <see cref="ProbeFlags.IsReply"/> and writes bytes 28..32 and 40..56.</summary>
    public static void WriteReply(Span<byte> packet, byte ttl, byte tos, long turnaroundNs, long responderReceiveNs)
    {
        RequireHeader(packet.Length, nameof(packet));
        packet[OffsetFlags] |= (byte)ProbeFlags.IsReply;
        packet[OffsetTtl] = ttl;
        packet[OffsetTos] = tos;
        packet.Slice(OffsetReserved30, ReservedLength).Clear();
        BinaryPrimitives.WriteInt64BigEndian(packet[OffsetTurnaroundNs..], turnaroundNs);
        BinaryPrimitives.WriteInt64BigEndian(packet[OffsetResponderReceiveNs..], responderReceiveNs);
    }

    /// <summary>
    /// A 72-byte MtuAck (protocol.md P-8.5): type 3, <see cref="ProbeFlags.IsReply"/>, TTL/TOS not available, the
    /// probe's token and seq, the received payload size at bytes 32..36, the acknowledged probe's MAC at 56..64,
    /// every other field 0. The caller then writes the echo MAC over [0..64).
    /// </summary>
    public static void WriteMtuAck(Span<byte> destination, SessionToken token, uint seq, uint receivedPayloadBytes, ulong ackedProbeMac)
    {
        RequireHeader(destination.Length, nameof(destination));
        var ack = destination[..HeaderLength];
        ack.Clear();
        Magic.CopyTo(ack);
        ack[OffsetVersion] = Version;
        ack[OffsetFlags] = (byte)ProbeFlags.IsReply;
        ack[OffsetType] = (byte)ProbeType.MtuAck;
        token.WriteTo(ack[OffsetToken..]);
        BinaryPrimitives.WriteUInt32BigEndian(ack[OffsetSeq..], seq);
        ack[OffsetTtl] = NotAvailable;
        ack[OffsetTos] = NotAvailable;
        BinaryPrimitives.WriteUInt32BigEndian(ack.Slice(OffsetSendNs, MtuAckSizeLength), receivedPayloadBytes);
        BinaryPrimitives.WriteUInt64BigEndian(ack[OffsetProbeMac..], ackedProbeMac);
    }

    private static void RequireHeader(int length, string parameterName)
    {
        if (length < HeaderLength)
        {
            throw new ArgumentException($"A probe is at least {HeaderLength} bytes.", parameterName);
        }
    }
}
