namespace NetworkTester.Protocol.Probes;

/// <summary>Byte 6 of a probe (protocol.md P-8).</summary>
public enum ProbeType : byte
{
    Echo = 1,
    Mtu = 2,
    MtuAck = 3,
}
