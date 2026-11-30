using System.Buffers.Binary;
using System.Globalization;
using NetworkTester.Protocol.Probes;
using static NetworkTester.Protocol.Tests.Support.GoldenValues;

namespace NetworkTester.Protocol.Tests.Support;

/// <summary>The four golden probes (protocol.md P-14) and their reviewable JSON description.</summary>
internal static class GoldenProbes
{
    public const string EchoSmall = "Probe_Echo_Small";
    public const string EchoLarge = "Probe_Echo_Large";
    public const string Mtu = "Probe_Mtu";
    public const string MtuAck = "Probe_MtuAck";

    public const uint EchoSeq = 0x89AB_CDEF;
    public const uint MtuSeq = 0x0000_0100;
    public const byte Ttl = 60;
    public const byte Tos = 0xB8;
    public const long SendNs = 1_234_567_890_123;
    public const long TurnaroundNs = 45_000;
    public const long ResponderReceiveNs = 987_654_321_000;
    public const int LargeBytes = 1_300;
    public const int MtuBytes = 1_472;

    public static IReadOnlyList<string> Names { get; } = [EchoSmall, EchoLarge, Mtu, MtuAck];

    public static SessionToken Token { get; } = SessionToken.FromBytes(TokenBytes);

    public static byte[] Build(string name)
    {
        using var mac = new ProbeMac(MacKey);
        return name switch
        {
            EchoSmall => Echo(mac, ProbeCodec.HeaderLength, ProbeFlags.None, EchoSeq),
            EchoLarge => Echo(mac, LargeBytes, ProbeFlags.Large, EchoSeq + 9),
            Mtu => MtuProbe(mac),
            MtuAck => Ack(mac),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown golden probe."),
        };
    }

    public static string Describe(byte[] packet)
    {
        if (!ProbeCodec.TryRead(packet, out var header))
        {
            throw new InvalidDataException("Not a probe.");
        }

        var token = new byte[SessionToken.Length];
        header.Token.WriteTo(token);
        var padding = packet[ProbeCodec.HeaderLength..];
        return FrameBytes.Indented(writer =>
        {
            writer.WriteStartObject();
            writer.WriteNumber("length", packet.Length);
            writer.WriteString("magic", Convert.ToHexString(packet[..4]));
            writer.WriteNumber("version", packet[ProbeCodec.OffsetVersion]);
            writer.WriteString("flags", header.Flags.ToString());
            writer.WriteString("type", header.Type.ToString());
            writer.WriteString("token", Convert.ToHexString(token));
            writer.WriteString("seq", "0x" + header.Seq.ToString("X8", CultureInfo.InvariantCulture));
            writer.WriteNumber("ttl", header.Ttl);
            writer.WriteNumber("tos", header.Tos);
            writer.WriteNumber("sendNs", header.SendNs);
            if (header.Type == ProbeType.MtuAck)
            {
                writer.WriteNumber("mtuAckReceivedBytes", header.MtuAckReceivedBytes);
            }

            writer.WriteNumber("turnaroundNs", header.TurnaroundNs);
            writer.WriteNumber("responderReceiveNs", header.ResponderReceiveNs);
            writer.WriteString("probeMac", header.ProbeMac.ToString("X16", CultureInfo.InvariantCulture));
            writer.WriteString("echoMac", header.EchoMac.ToString("X16", CultureInfo.InvariantCulture));
            writer.WriteNumber("paddingBytes", padding.Length);
            writer.WriteString("paddingFill", padding.Length == 0 ? "none"
                : padding.All(b => b == Padding) ? "0x" + Padding.ToString("X2", CultureInfo.InvariantCulture) : "mixed");
            writer.WriteEndObject();
        });
    }

    private static byte[] Echo(ProbeMac mac, int length, ProbeFlags flags, uint seq)
    {
        var packet = Padded(length);
        ProbeCodec.Write(packet, new ProbeHeader(flags, ProbeType.Echo, Token, seq, 0, 0, SendNs, 0, 0, 0, 0));
        mac.WriteProbeMac(packet);
        ProbeCodec.WriteReply(packet, Ttl, Tos, TurnaroundNs, ResponderReceiveNs);
        mac.WriteEchoMac(packet);
        return packet;
    }

    private static byte[] MtuProbe(ProbeMac mac)
    {
        var packet = Padded(MtuBytes);
        ProbeCodec.Write(packet, new ProbeHeader(ProbeFlags.None, ProbeType.Mtu, Token, MtuSeq, 0, 0, SendNs, 0, 0, 0, 0));
        mac.WriteProbeMac(packet);
        return packet;
    }

    private static byte[] Ack(ProbeMac mac)
    {
        var probe = MtuProbe(mac);
        var packet = new byte[ProbeLimits.MtuAckBytes];
        ProbeCodec.WriteMtuAck(packet, Token, MtuSeq, (uint)probe.Length, BinaryPrimitives.ReadUInt64BigEndian(probe.AsSpan(ProbeCodec.OffsetProbeMac)));
        mac.WriteEchoMac(packet);
        return packet;
    }

    private static byte[] Padded(int length)
    {
        var packet = new byte[length];
        packet.AsSpan(ProbeCodec.HeaderLength).Fill(Padding);
        return packet;
    }
}
