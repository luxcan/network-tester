using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NetworkTester.Protocol.Serialization;

/// <summary>
/// Wall-clock times as ISO-8601 UTC text ending in <c>Z</c> (protocol.md P-3, PRP 06 G4). Reading accepts any
/// explicit offset and converts to UTC; text without an offset is refused (it would be read as local time).
/// </summary>
internal sealed class UtcDateTimeOffsetJsonConverter : JsonConverter<DateTimeOffset>
{
    private const string Format = "yyyy-MM-ddTHH:mm:ss.fffffffZ";
    private const int OffsetSuffixLength = 6;

    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String
            || !reader.TryGetDateTimeOffset(out var value)
            || !HasExplicitOffset(reader.GetString()!))
        {
            throw new JsonException("A time is ISO-8601 UTC text, e.g. 2026-01-02T03:04:05.0000000Z.");
        }

        return value.ToUniversalTime();
    }

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value.UtcDateTime.ToString(Format, CultureInfo.InvariantCulture));
    }

    private static bool HasExplicitOffset(string text) =>
        text.EndsWith('Z') || text.EndsWith('z')
        || (text.Length > OffsetSuffixLength && text[^OffsetSuffixLength] is '+' or '-' && text[^3] == ':');
}
