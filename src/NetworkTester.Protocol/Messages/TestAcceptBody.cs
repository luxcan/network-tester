using System.Text;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Protocol.Messages;

/// <summary>
/// The responder's grant (protocol.md P-4.1). <see cref="SessionToken"/> (16 B) and <see cref="MacKey"/> (32 B)
/// are empty only for a preflight. <see cref="object.ToString"/> never prints them (PRP 06 G14). <see cref="DataPort"/>
/// is the responder's data port for this session (PRP 09: the peer's data port is not stored at pairing); optional and
/// omitted when null, so an older responder means the default port.
/// </summary>
public sealed record TestAcceptBody(
    byte[] SessionToken,
    byte[] MacKey,
    TestSpec Granted,
    IReadOnlyList<string> GrantReasons,
    long ExpiresAfterMs,
    bool Heavy,
    int? DataPort = null)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("SessionToken = (redacted), MacKey = (redacted), Granted = ").Append(Granted)
            .Append(", GrantReasons = ").Append(GrantReasons.Count)
            .Append(", ExpiresAfterMs = ").Append(ExpiresAfterMs)
            .Append(", Heavy = ").Append(Heavy)
            .Append(", DataPort = ").Append(DataPort);
        return true;
    }
}
