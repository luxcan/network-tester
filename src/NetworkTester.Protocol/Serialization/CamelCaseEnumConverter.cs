using System.Text.Json;
using System.Text.Json.Serialization;

namespace NetworkTester.Protocol.Serialization;

/// <summary>
/// Enums as camelCase strings (protocol.md P-3). <see cref="JsonStringEnumConverter{TEnum}"/> ignores the
/// property naming policy, so the policy is given here; integers are refused (PRP 06 G1). A member carrying
/// <see cref="JsonStringEnumMemberNameAttribute"/> keeps its own name (<c>IpVersion</c> → <c>"ipv4"</c>).
/// </summary>
internal sealed class CamelCaseEnumConverter<TEnum>() : JsonStringEnumConverter<TEnum>(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
    where TEnum : struct, Enum;
