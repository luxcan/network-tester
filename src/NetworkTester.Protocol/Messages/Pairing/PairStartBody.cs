using System.Text;

namespace NetworkTester.Protocol.Messages.Pairing;

/// <summary>CPace step 3 (protocol.md P-7): <see cref="Ya"/> 32 B, <see cref="AdA"/> 1-64 B. Never printed (PRP 06 G14).</summary>
public sealed record PairStartBody(byte[] Ya, byte[] AdA)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Ya = (redacted), AdA = ").Append(AdA.Length).Append(" B");
        return true;
    }
}
