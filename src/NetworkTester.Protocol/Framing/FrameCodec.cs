using System.Buffers;
using System.Buffers.Binary;
using System.Text.Json;
using NetworkTester.Protocol.Serialization;

namespace NetworkTester.Protocol.Framing;

/// <summary>
/// The control-channel frame (protocol.md P-3): a 4-byte big-endian length, then exactly that many bytes of UTF-8
/// JSON envelope, 1..65,536. Stateless; the per-connection seq state lives in <c>ControlConnection</c> (PRP 07),
/// which calls <see cref="EnsureSeqIncreasing"/>.
/// </summary>
public static class FrameCodec
{
    public const int MaxFrameBytes = 65_536;
    public const int MaxTypeLength = 64;

    private const int LengthPrefixBytes = 4;

    /// <summary>
    /// Writes length and payload in ONE <see cref="Stream.WriteAsync(ReadOnlyMemory{byte}, CancellationToken)"/>
    /// (one TLS record, PRP 06 G9). <see cref="FrameTooLargeException"/> before anything is written when the
    /// envelope is over the limit.
    /// </summary>
    public static async ValueTask WriteAsync(Stream stream, Envelope envelope, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(envelope);
        ValidateEnvelope(envelope);
        var json = JsonSerializer.SerializeToUtf8Bytes(envelope, ProtocolJsonContext.Default.Envelope);
        if (json.Length is 0 or > MaxFrameBytes)
        {
            throw new FrameTooLargeException(json.Length);
        }

        var frameLength = LengthPrefixBytes + json.Length;
        var buffer = ArrayPool<byte>.Shared.Rent(frameLength);
        try
        {
            BinaryPrimitives.WriteUInt32BigEndian(buffer, (uint)json.Length);
            json.CopyTo(buffer, LengthPrefixBytes);
            await stream.WriteAsync(buffer.AsMemory(0, frameLength), ct).ConfigureAwait(false);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// Reads one frame. Null = clean end of stream at a frame boundary. <see cref="EndOfStreamException"/> = the
    /// stream ended inside a frame; <see cref="FrameTooLargeException"/> = length 0 or above the limit (close, never
    /// answer: P-3); <see cref="JsonException"/> / <see cref="InvalidDataException"/> = a bad envelope.
    /// </summary>
    public static async ValueTask<Envelope?> ReadAsync(Stream stream, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var head = new byte[LengthPrefixBytes];
        var got = await stream.ReadAtLeastAsync(head, LengthPrefixBytes, throwOnEndOfStream: false, ct).ConfigureAwait(false);
        if (got == 0)
        {
            return null;
        }

        if (got < LengthPrefixBytes)
        {
            throw new EndOfStreamException("The stream ended inside a frame header.");
        }

        var length = BinaryPrimitives.ReadUInt32BigEndian(head);
        if (length is 0 or > MaxFrameBytes)
        {
            throw new FrameTooLargeException((int)Math.Min(length, int.MaxValue));
        }

        var body = ArrayPool<byte>.Shared.Rent((int)length);
        try
        {
            await stream.ReadExactlyAsync(body.AsMemory(0, (int)length), ct).ConfigureAwait(false);

            // The JsonElement converter copies the body out of the pooled buffer (PRP 06 G10).
            var envelope = JsonSerializer.Deserialize(body.AsSpan(0, (int)length), ProtocolJsonContext.Default.Envelope)
                ?? throw new InvalidDataException("envelope");
            ValidateEnvelope(envelope);
            return envelope;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(body);
        }
    }

    /// <summary><see cref="InvalidDataException"/> unless <paramref name="seq"/> &gt; <paramref name="previousSeq"/> (P-3): the caller closes.</summary>
    public static void EnsureSeqIncreasing(long previousSeq, long seq)
    {
        if (seq <= previousSeq)
        {
            throw new InvalidDataException($"seq {seq} does not follow {previousSeq}.");
        }
    }

    private static void ValidateEnvelope(Envelope envelope)
    {
        if (envelope.Type.Length is 0 or > MaxTypeLength)
        {
            throw new InvalidDataException("type");
        }

        if (envelope.V < 1)
        {
            throw new InvalidDataException("v");
        }

        if (envelope.Seq < 1)
        {
            throw new InvalidDataException("seq");
        }

        if (envelope.Body.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("body");
        }
    }
}
