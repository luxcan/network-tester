using System.Text;

namespace NetworkTester.Protocol.Messages.Pairing;

/// <summary>CPace step 5 (protocol.md P-7): <see cref="TagA"/> 64 B. Never printed (PRP 06 G14).</summary>
public sealed record PairConfirmBody(byte[] TagA)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("TagA = (redacted, ").Append(TagA.Length).Append(" B)");
        return true;
    }
}
