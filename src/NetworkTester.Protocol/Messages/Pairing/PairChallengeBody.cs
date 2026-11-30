using System.Text;

namespace NetworkTester.Protocol.Messages.Pairing;

/// <summary>CPace step 4 (protocol.md P-7): <see cref="Yb"/> 32 B, <see cref="AdB"/> 1-64 B, <see cref="TagB"/> 64 B. Never printed (G14).</summary>
public sealed record PairChallengeBody(byte[] Yb, byte[] AdB, byte[] TagB)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Yb = (redacted), AdB = ").Append(AdB.Length).Append(" B, TagB = (redacted)");
        return true;
    }
}
