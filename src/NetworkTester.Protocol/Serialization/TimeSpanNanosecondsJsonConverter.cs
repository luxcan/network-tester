using System.Text.Json;
using System.Text.Json.Serialization;

namespace NetworkTester.Protocol.Serialization;

/// <summary>
/// Every <see cref="TimeSpan"/> on the wire is int64 nanoseconds (protocol.md P-3, PRP 06 G4). Precision is the
/// <see cref="TimeSpan"/> tick (100 ns); a value that does not fit either way is a <see cref="JsonException"/>.
/// </summary>
internal sealed class TimeSpanNanosecondsJsonConverter : JsonConverter<TimeSpan>
{
    public override TimeSpan Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.Number || !reader.TryGetInt64(out var nanoseconds))
        {
            throw new JsonException("A duration is int64 nanoseconds.");
        }

        return TimeSpan.FromTicks(nanoseconds / TimeSpan.NanosecondsPerTick);
    }

    public override void Write(Utf8JsonWriter writer, TimeSpan value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        long nanoseconds;
        try
        {
            nanoseconds = checked(value.Ticks * TimeSpan.NanosecondsPerTick);
        }
        catch (OverflowException ex)
        {
            throw new JsonException("The duration does not fit int64 nanoseconds.", ex);
        }

        writer.WriteNumberValue(nanoseconds);
    }
}
