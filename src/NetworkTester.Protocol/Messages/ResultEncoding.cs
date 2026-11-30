namespace NetworkTester.Protocol.Messages;

/// <summary>
/// The ONE codec for <c>Result.responder</c> (protocol.md P-4.1): the received bitmap (bit i, LSB-first within
/// each byte) and the receive times as zig-zag signed LEB128 varints of the difference from the previous value
/// (the first from 0), so a reordered probe's negative delta encodes. Chunks hold at most
/// <see cref="ResultBody.MaxProbesPerChunk"/> probes.
/// </summary>
public static class ResultEncoding
{
    private const int MaxVarintBytes = 10;
    private const int BitsPerByte = 8;
    private const int PayloadBitsPerVarintByte = 7;
    private const byte ContinuationBit = 0x80;
    private const byte PayloadMask = 0x7F;

    public static int BitmapLength(int probeCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(probeCount);
        return (probeCount + BitsPerByte - 1) / BitsPerByte;
    }

    public static void SetReceived(Span<byte> bitmap, int index)
    {
        CheckIndex(bitmap.Length, index);
        bitmap[index / BitsPerByte] |= (byte)(1 << (index % BitsPerByte));
    }

    public static bool IsReceived(ReadOnlySpan<byte> bitmap, int index)
    {
        CheckIndex(bitmap.Length, index);
        return (bitmap[index / BitsPerByte] & (1 << (index % BitsPerByte))) != 0;
    }

    public static byte[] EncodeReceiveTimes(ReadOnlySpan<long> receiveNs)
    {
        var length = 0;
        var previous = 0L;
        try
        {
            foreach (var value in receiveNs)
            {
                length += VarintLength(ZigZag(checked(value - previous)));
                previous = value;
            }
        }
        catch (OverflowException ex)
        {
            // The decoder refuses a sum that overflows int64, so the encoder refuses the difference that would need it.
            throw new ArgumentException("A receive-time difference overflows int64.", nameof(receiveNs), ex);
        }

        var encoded = new byte[length];
        var offset = 0;
        previous = 0L;
        foreach (var value in receiveNs)
        {
            var zigZag = ZigZag(value - previous);
            while (zigZag >= ContinuationBit)
            {
                encoded[offset++] = (byte)((zigZag & PayloadMask) | ContinuationBit);
                zigZag >>= PayloadBitsPerVarintByte;
            }

            encoded[offset++] = (byte)zigZag;
            previous = value;
        }

        return encoded;
    }

    /// <summary>
    /// Decodes exactly <paramref name="expectedCount"/> values; <see cref="InvalidDataException"/> when the bytes end
    /// early, run past the last value, hold a varint longer than 10 bytes, or overflow int64.
    /// </summary>
    public static long[] DecodeReceiveTimes(ReadOnlySpan<byte> encoded, int expectedCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(expectedCount);
        if (expectedCount > encoded.Length)
        {
            throw new InvalidDataException("receiveTimesNs: fewer bytes than values.");
        }

        var values = new long[expectedCount];
        var offset = 0;
        var previous = 0L;
        for (var i = 0; i < expectedCount; i++)
        {
            var zigZag = ReadVarint(encoded, ref offset);
            var delta = (long)(zigZag >> 1) ^ -(long)(zigZag & 1);
            try
            {
                previous = checked(previous + delta);
            }
            catch (OverflowException ex)
            {
                throw new InvalidDataException("receiveTimesNs: value overflows int64.", ex);
            }

            values[i] = previous;
        }

        if (offset != encoded.Length)
        {
            throw new InvalidDataException("receiveTimesNs: bytes left after the last value.");
        }

        return values;
    }

    private static ulong ReadVarint(ReadOnlySpan<byte> encoded, ref int offset)
    {
        ulong result = 0;
        for (var i = 0; i < MaxVarintBytes; i++)
        {
            if (offset >= encoded.Length)
            {
                throw new InvalidDataException("receiveTimesNs: truncated varint.");
            }

            var b = encoded[offset++];
            if (i == MaxVarintBytes - 1 && b > 1)
            {
                throw new InvalidDataException("receiveTimesNs: varint overflows 64 bits.");
            }

            result |= (ulong)(b & PayloadMask) << (PayloadBitsPerVarintByte * i);
            if ((b & ContinuationBit) == 0)
            {
                return result;
            }
        }

        throw new InvalidDataException("receiveTimesNs: varint longer than 10 bytes.");
    }

    private static ulong ZigZag(long value) => (ulong)((value << 1) ^ (value >> 63));

    private static int VarintLength(ulong value)
    {
        var length = 1;
        while (value >= ContinuationBit)
        {
            value >>= PayloadBitsPerVarintByte;
            length++;
        }

        return length;
    }

    private static void CheckIndex(int bitmapLength, int index)
    {
        if ((uint)index >= (uint)(bitmapLength * BitsPerByte))
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, "Index is outside the bitmap.");
        }
    }
}
