using System.Text.Json;
using System.Text.Json.Serialization;
using NetworkTester.Domain.Runs;

namespace NetworkTester.Protocol.Serialization;

/// <summary><see cref="RunId"/> as upper-case GUID text (protocol.md P-3), read in either case.</summary>
internal sealed class RunIdJsonConverter : JsonConverter<RunId>
{
    public override RunId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String
            || !Guid.TryParseExact(reader.GetString(), "D", out var value))
        {
            throw new JsonException("A run id is GUID \"D\" text.");
        }

        return new RunId(value);
    }

    public override void Write(Utf8JsonWriter writer, RunId value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value.ToString());
    }
}
