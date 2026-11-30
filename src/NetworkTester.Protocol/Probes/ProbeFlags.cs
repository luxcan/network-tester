using System.Diagnostics.CodeAnalysis;

namespace NetworkTester.Protocol.Probes;

/// <summary>Byte 5 of a probe (protocol.md P-8). <see cref="IsReply"/> is set by the side that answers.</summary>
[Flags]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "Wire name fixed by contracts.md section 4 and protocol.md P-8.")]
public enum ProbeFlags : byte
{
    None = 0,
    IsReply = 1,
    Large = 2,
    Warmup = 4,
    NoDf = 8,
}
