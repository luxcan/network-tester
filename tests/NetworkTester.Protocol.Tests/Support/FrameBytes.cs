using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Serialization;

namespace NetworkTester.Protocol.Tests.Support;

/// <summary>Frame bytes, envelopes from JSON text, and the pretty-printed JSON twin of a frame.</summary>
internal static class FrameBytes
{
    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public static byte[] Of(Envelope envelope)
    {
        using var stream = new MemoryStream();
        FrameCodec.WriteAsync(stream, envelope, CancellationToken.None).AsTask().GetAwaiter().GetResult();
        return stream.ToArray();
    }

    /// <summary>A frame around raw JSON text, with no validation: for hostile-input tests.</summary>
    public static byte[] OfJson(string json)
    {
        var payload = s_utf8.GetBytes(json);
        var frame = new byte[4 + payload.Length];
        BinaryPrimitives.WriteUInt32BigEndian(frame, (uint)payload.Length);
        payload.CopyTo(frame, 4);
        return frame;
    }

    public static string Payload(ReadOnlySpan<byte> frame) => s_utf8.GetString(frame[4..]);

    public static Envelope Read(byte[] frame) =>
        FrameCodec.ReadAsync(new MemoryStream(frame), CancellationToken.None).AsTask().GetAwaiter().GetResult()!;

    public static Envelope EnvelopeFromJson(string json) =>
        JsonSerializer.Deserialize(json, ProtocolJsonContext.Default.Envelope)!;

    /// <summary>The envelope with its body edited as a JSON tree.</summary>
    public static Envelope WithBody(Envelope envelope, Action<JsonObject> edit)
    {
        var body = JsonNode.Parse(envelope.Body.GetRawText())!.AsObject();
        edit(body);
        using var document = JsonDocument.Parse(body.ToJsonString());
        return envelope with { Body = document.RootElement.Clone() };
    }

    public static string BodyText(Envelope envelope) => envelope.Body.GetRawText();

    /// <summary>The <c>.json</c> twin: the frame's JSON, indented, CRLF, final newline (protocol.md P-14).</summary>
    public static string Twin(ReadOnlySpan<byte> frame)
    {
        using var document = JsonDocument.Parse(frame[4..].ToArray());
        return Indented(document.RootElement.WriteTo);
    }

    public static string Indented(Action<Utf8JsonWriter> write)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, NewLine = "\r\n" }))
        {
            write(writer);
        }

        return s_utf8.GetString(stream.ToArray()) + "\r\n";
    }
}
