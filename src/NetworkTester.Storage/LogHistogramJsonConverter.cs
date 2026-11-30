using System.Text.Json;
using System.Text.Json.Serialization;
using NetworkTester.Domain.Statistics;

namespace NetworkTester.Storage;

/// <summary>A <see cref="LogHistogram"/> as the base64 of <see cref="LogHistogram.ToBytes"/>.</summary>
internal sealed class LogHistogramJsonConverter : JsonConverter<LogHistogram>
{
    public override LogHistogram Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        LogHistogram.FromBytes(reader.GetBytesFromBase64());

    public override void Write(Utf8JsonWriter writer, LogHistogram value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        writer.WriteBase64StringValue(value.ToBytes());
    }
}
