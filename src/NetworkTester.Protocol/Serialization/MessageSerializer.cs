using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using NetworkTester.Domain.Runs;
using NetworkTester.Protocol.Framing;

namespace NetworkTester.Protocol.Serialization;

/// <summary>
/// Bodies in and out of an <see cref="Envelope"/>, always through <see cref="ProtocolJsonContext"/>.
/// The receiving side (PRPs 07/08) checks in this order:
/// <list type="number">
/// <item><c>!MessageTypes.IsKnown(envelope.Type)</c> → reply <c>Error{UnsupportedType, detail: type}</c>, keep the connection.</item>
/// <item>A <c>TestRequest</c> whose <see cref="TryReadSpecKind"/> is not <see cref="SpecKinds.IsKnown"/> →
/// <c>TestReject{unknownKind}</c>, keep the connection.</item>
/// <item><see cref="Unwrap{T}"/> throws <see cref="JsonException"/> (shape) or <see cref="InvalidDataException"/>
/// (sizes, ranges) → <c>Error{BadMessage}</c>, close.</item>
/// </list>
/// </summary>
public static class MessageSerializer
{
    private const string SpecProperty = "spec";
    private const string KindProperty = "$kind";

    /// <summary>Validates and serialises <paramref name="body"/> into an envelope of protocol version <see cref="ProtocolVersions.Max"/>.</summary>
    public static Envelope Wrap<T>(string type, T body, RunId? runId, long seq)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        ArgumentNullException.ThrowIfNull(body);
        ArgumentOutOfRangeException.ThrowIfLessThan(seq, 1);
        BodyValidator.Validate(body);
        return new Envelope(type, ProtocolVersions.Max, runId, seq, JsonSerializer.SerializeToElement(body, TypeInfo<T>()));
    }

    /// <summary>
    /// Reads the body as <typeparamref name="T"/>: <see cref="JsonException"/> when the shape is wrong (missing,
    /// mistyped or null members), <see cref="InvalidDataException"/> naming the field when a size or range is wrong.
    /// </summary>
    public static T Unwrap<T>(Envelope envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        if (envelope.Body.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("The body is not a JSON object.");
        }

        var body = envelope.Body.Deserialize(TypeInfo<T>()) ?? throw new JsonException("The body is null.");
        BodyValidator.Validate(body);
        return body;
    }

    /// <summary>Reads <c>body.spec.$kind</c> without deserialising, so an unknown kind can be refused politely (PRP 06 G6).</summary>
    public static bool TryReadSpecKind(Envelope envelope, out string? kind)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        kind = null;
        if (envelope.Body.ValueKind != JsonValueKind.Object
            || !envelope.Body.TryGetProperty(SpecProperty, out var spec)
            || spec.ValueKind != JsonValueKind.Object
            || !spec.TryGetProperty(KindProperty, out var kindElement)
            || kindElement.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        kind = kindElement.GetString();
        return true;
    }

    private static JsonTypeInfo<T> TypeInfo<T>() =>
        ProtocolJsonContext.Default.GetTypeInfo(typeof(T)) as JsonTypeInfo<T>
        ?? throw new NotSupportedException(typeof(T).Name + " is not registered in ProtocolJsonContext.");
}
