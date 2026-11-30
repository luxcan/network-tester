using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NetworkTester.Protocol.Serialization;

/// <summary>GUIDs as upper-case "D" text on the wire, read in either case (protocol.md P-3, PRP 06 G3).</summary>
internal sealed class UpperCaseGuidJsonConverter : JsonConverter<Guid>
{
    private const int TextLength = 36;

    public override Guid Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String
            || !Guid.TryParseExact(reader.GetString(), "D", out var value))
        {
            throw new JsonException("A GUID is \"D\" text, e.g. 0F8FAD5B-D9CB-469F-A165-70867728950E.");
        }

        return value;
    }

    public override void Write(Utf8JsonWriter writer, Guid value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Span<char> text = stackalloc char[TextLength];
        value.TryFormat(text, out _, "D");
        for (var i = 0; i < text.Length; i++)
        {
            text[i] = char.ToUpper(text[i], CultureInfo.InvariantCulture);
        }

        writer.WriteStringValue(text);
    }
}
