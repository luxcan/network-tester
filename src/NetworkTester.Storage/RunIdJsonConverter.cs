using System.Text.Json;
using System.Text.Json.Serialization;
using NetworkTester.Domain.Runs;

namespace NetworkTester.Storage;

/// <summary>A <see cref="RunId"/> as its upper-case GUID text.</summary>
internal sealed class RunIdJsonConverter : JsonConverter<RunId>
{
    public override RunId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        RunId.Parse(reader.GetString() ?? throw new JsonException("A run id is null."));

    public override void Write(Utf8JsonWriter writer, RunId value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value.ToString());
    }
}
