using System.Text.Json.Serialization;

namespace NetworkTester.Engine.SelfTest;

/// <summary><c>SelfTest.LastJson</c>'s shape: camelCase, enums as names, unknown members skipped (source-generated).</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip)]
[JsonSerializable(typeof(SelfTestResult))]
internal sealed partial class SelfTestJsonContext : JsonSerializerContext;
