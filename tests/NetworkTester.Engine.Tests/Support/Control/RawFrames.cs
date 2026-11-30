using System.Buffers.Binary;
using System.Text.Json;
using NetworkTester.Protocol;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Serialization;

namespace NetworkTester.Engine.Tests.Support.Control;

/// <summary>Frames written and read by hand, bypassing <c>ControlConnection</c>'s numbering: the hostile peer of a test.</summary>
internal static class RawFrames
{
    public static Envelope Envelope<T>(string type, T body, long seq) => MessageSerializer.Wrap(type, body, null, seq);

    public static Envelope Json(string type, string bodyJson, long seq)
    {
        using var document = JsonDocument.Parse(bodyJson);
        return new Envelope(type, ProtocolVersions.Max, null, seq, document.RootElement.Clone());
    }

    public static ValueTask WriteAsync(Stream stream, Envelope envelope) => FrameCodec.WriteAsync(stream, envelope, CancellationToken.None);

    /// <summary>Only a length prefix (P-3 says close on a length above 65,536 and never answer).</summary>
    public static async Task WriteLengthOnlyAsync(Stream stream, uint length)
    {
        var head = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(head, length);
        await stream.WriteAsync(head);
        await stream.FlushAsync();
    }

    /// <summary>The next frame, or null at end of stream; a transport error (the peer reset) also reads as null.</summary>
    public static async Task<Envelope?> ReadAsync(Stream stream)
    {
        try
        {
            return await FrameCodec.ReadAsync(stream, CancellationToken.None);
        }
        catch (Exception ex) when (ex is IOException or System.Security.Authentication.AuthenticationException or ObjectDisposedException)
        {
            return null;
        }
    }
}
