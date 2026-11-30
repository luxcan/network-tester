using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using NetworkTester.Domain.Runs;

namespace NetworkTester.Protocol.Framing;

/// <summary>
/// The JSON envelope of every control frame (protocol.md P-3). <see cref="RunId"/> is always written, as
/// <c>null</c> outside a run; <see cref="Body"/> is a JSON object read with <see cref="Serialization.MessageSerializer"/>.
/// <see cref="object.ToString"/> never prints the body, which may carry a session token, MAC key or pairing tag (PRP 06 G14).
/// </summary>
public sealed record Envelope(
    string Type,
    int V,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] RunId? RunId,
    long Seq,
    JsonElement Body)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Type = ").Append(Type)
            .Append(", V = ").Append(V)
            .Append(", RunId = ").Append(RunId)
            .Append(", Seq = ").Append(Seq)
            .Append(", Body = (").Append(Body.ValueKind).Append(", redacted)");
        return true;
    }
}
