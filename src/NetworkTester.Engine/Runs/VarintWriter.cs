using System.Buffers;
using System.Buffers.Binary;
using System.Text;

namespace NetworkTester.Engine.Runs;

/// <summary>
/// The binary body of a sample chunk (before Brotli): LEB128 varints, zig-zag for signed values, fixed 8-byte
/// little-endian doubles, length-prefixed UTF-8 text. Read back by <see cref="VarintReader"/>. (Domain's
/// <c>LogHistogram</c> and Protocol's <c>ResultEncoding</c> keep their own private varint code for their own formats.)
/// </summary>
internal sealed class VarintWriter
{
    private const byte ContinuationBit = 0x80;
    private const byte PayloadMask = 0x7F;
    private const int PayloadBits = 7;
    private const int DoubleBytes = 8;

    private readonly ArrayBufferWriter<byte> _buffer = new();

    public ReadOnlySpan<byte> Written => _buffer.WrittenSpan;

    public void WriteUnsigned(ulong value)
    {
        var span = _buffer.GetSpan(10);
        var offset = 0;
        while (value >= ContinuationBit)
        {
            span[offset++] = (byte)((value & PayloadMask) | ContinuationBit);
            value >>= PayloadBits;
        }

        span[offset++] = (byte)value;
        _buffer.Advance(offset);
    }

    public void WriteSigned(long value) => WriteUnsigned((ulong)((value << 1) ^ (value >> 63)));

    public void WriteCount(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        WriteUnsigned((ulong)count);
    }

    public void WriteByte(byte value)
    {
        _buffer.GetSpan(1)[0] = value;
        _buffer.Advance(1);
    }

    public void WriteBool(bool value) => WriteByte(value ? (byte)1 : (byte)0);

    public void WriteDouble(double value)
    {
        BinaryPrimitives.WriteDoubleLittleEndian(_buffer.GetSpan(DoubleBytes), value);
        _buffer.Advance(DoubleBytes);
    }

    public void WriteNullableDouble(double? value)
    {
        WriteBool(value is not null);
        if (value is { } present)
        {
            WriteDouble(present);
        }
    }

    public void WriteNullableSigned(long? value)
    {
        WriteBool(value is not null);
        if (value is { } present)
        {
            WriteSigned(present);
        }
    }

    /// <summary>0 = null, 1 = false, 2 = true.</summary>
    public void WriteNullableBool(bool? value) => WriteByte(value is null ? (byte)0 : value.Value ? (byte)2 : (byte)1);

    public void WriteString(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var bytes = Encoding.UTF8.GetBytes(value);
        WriteCount(bytes.Length);
        WriteBytes(bytes);
    }

    public void WriteBytes(ReadOnlySpan<byte> bytes)
    {
        bytes.CopyTo(_buffer.GetSpan(bytes.Length));
        _buffer.Advance(bytes.Length);
    }

    public void WriteBlob(ReadOnlySpan<byte> bytes)
    {
        WriteCount(bytes.Length);
        WriteBytes(bytes);
    }
}
