using System.Text.Json;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Serialization;

namespace NetworkTester.Engine.Pairing;

/// <summary>Reads a pairing frame from the wire, which is hostile (G16): a body that does not decode or validate is a BadMessage.</summary>
internal static class PairingWire
{
    /// <summary>False when <paramref name="envelope"/> is not <paramref name="type"/> or its body is malformed.</summary>
    public static bool TryRead<T>(Envelope envelope, string type, out T? body)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(envelope);
        body = null;
        if (envelope.Type != type)
        {
            return false;
        }

        try
        {
            body = MessageSerializer.Unwrap<T>(envelope);
            return true;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or FormatException)
        {
            return false;
        }
    }

    /// <summary>The <c>Error</c> body of <paramref name="envelope"/>, or null when it is not a well-formed Error.</summary>
    public static ErrorBody? ReadError(Envelope envelope) =>
        TryRead<ErrorBody>(envelope, MessageTypes.Error, out var error) ? error : null;
}
