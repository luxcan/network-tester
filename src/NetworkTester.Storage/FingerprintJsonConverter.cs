using System.Text.Json;
using System.Text.Json.Serialization;
using NetworkTester.Domain.Devices;

namespace NetworkTester.Storage;

/// <summary>A <see cref="Fingerprint"/> as 64 upper-case hex characters (empty for an empty fingerprint).</summary>
internal sealed class FingerprintJsonConverter : JsonConverter<Fingerprint>
{
    public override Fingerprint Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var hex = reader.GetString() ?? throw new JsonException("A fingerprint is null.");
        return hex.Length == 0 ? default : Fingerprint.FromHex(hex);
    }

    public override void Write(Utf8JsonWriter writer, Fingerprint value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value.ToHex());
    }
}
