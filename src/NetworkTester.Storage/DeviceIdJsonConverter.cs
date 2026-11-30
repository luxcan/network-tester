using System.Text.Json;
using System.Text.Json.Serialization;
using NetworkTester.Domain.Devices;

namespace NetworkTester.Storage;

/// <summary>A <see cref="DeviceId"/> as its upper-case GUID text.</summary>
internal sealed class DeviceIdJsonConverter : JsonConverter<DeviceId>
{
    public override DeviceId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        DeviceId.Parse(reader.GetString() ?? throw new JsonException("A device id is null."));

    public override void Write(Utf8JsonWriter writer, DeviceId value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value.ToString());
    }
}
