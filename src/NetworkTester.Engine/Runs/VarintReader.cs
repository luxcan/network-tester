using System.Buffers.Binary;
using System.Text;

namespace NetworkTester.Engine.Runs;

/// <summary>Reads what <see cref="VarintWriter"/> wrote; <see cref="InvalidDataException"/> on truncated or malformed data.</summary>
internal ref struct VarintReader(ReadOnlySpan<byte> data)
{
    private const int MaxVarintBytes = 10;
    private const byte ContinuationBit = 0x80;
    private const byte PayloadMask = 0x7F;
    private const int PayloadBits = 7;
    private const int DoubleBytes = 8;

    private readonly ReadOnlySpan<byte> _data = data;
    private int _offset;

    public readonly bool AtEnd => _offset == _data.Length;

    public ulong ReadUnsigned()
    {
        ulong result = 0;
        for (var i = 0; i < MaxVarintBytes; i++)
        {
            var b = ReadByte();
            result |= (ulong)(b & PayloadMask) << (PayloadBits * i);
            if ((b & ContinuationBit) == 0)
            {
                return result;
            }
        }

        throw new InvalidDataException("A varint in the sample chunk is longer than 10 bytes.");
    }

    public long ReadSigned()
    {
        var zigZag = ReadUnsigned();
        return (long)(zigZag >> 1) ^ -(long)(zigZag & 1);
    }

    /// <summary>A count, at most the bytes left (every item takes at least one byte), so a corrupt count cannot allocate.</summary>
    public int ReadCount()
    {
        var count = ReadUnsigned();
        if (count > (ulong)(_data.Length - _offset))
        {
            throw new InvalidDataException("A count in the sample chunk exceeds its remaining bytes.");
        }

        return (int)count;
    }

    public byte ReadByte()
    {
        if (_offset >= _data.Length)
        {
            throw new InvalidDataException("The sample chunk ends early.");
        }

        return _data[_offset++];
    }

    public bool ReadBool() => ReadByte() switch
    {
        0 => false,
        1 => true,
        _ => throw new InvalidDataException("A boolean in the sample chunk is not 0 or 1."),
    };

    public double ReadDouble() => BinaryPrimitives.ReadDoubleLittleEndian(Take(DoubleBytes));

    public double? ReadNullableDouble() => ReadBool() ? ReadDouble() : null;

    public long? ReadNullableSigned() => ReadBool() ? ReadSigned() : null;

    public bool? ReadNullableBool() => ReadByte() switch
    {
        0 => null,
        1 => false,
        2 => true,
        _ => throw new InvalidDataException("A nullable boolean in the sample chunk is not 0, 1 or 2."),
    };

    public string ReadString() => Encoding.UTF8.GetString(Take(ReadCount()));

    public byte[] ReadBlob() => Take(ReadCount()).ToArray();

    private ReadOnlySpan<byte> Take(int length)
    {
        if (length > _data.Length - _offset)
        {
            throw new InvalidDataException("The sample chunk ends early.");
        }

        var slice = _data.Slice(_offset, length);
        _offset += length;
        return slice;
    }
}
