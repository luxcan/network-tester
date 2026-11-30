using System.Text.Json;
using System.Text.Json.Serialization;

namespace NetworkTester.Storage;

/// <summary>
/// The ONE serializer options object for the JSON columns (PRP 05): reflection System.Text.Json, camelCase, nulls
/// left out, unknown members ignored, enums as names. A later PRP that stores a record with a non-serialisable
/// member adds its converter here, never a second options object.
/// </summary>
internal static class StorageJson
{
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static T Deserialize<T>(string json) =>
        JsonSerializer.Deserialize<T>(json, Options)
        ?? throw new JsonException($"A stored {typeof(T).Name} is null.");

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip,
            Converters =
            {
                new JsonStringEnumConverter(),
                new DeviceIdJsonConverter(),
                new RunIdJsonConverter(),
                new FingerprintJsonConverter(),
                new LogHistogramJsonConverter(),
            },
        };
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}
