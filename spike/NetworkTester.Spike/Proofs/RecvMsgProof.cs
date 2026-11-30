using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using NetworkTester.Spike.Interop;
using NetworkTester.Spike.Reporting;

namespace NetworkTester.Spike.Proofs;

/// <summary>
/// recvmsg: <c>WSARecvMsg</c> (through <c>SIO_GET_EXTENSION_FUNCTION_POINTER</c>) with <c>IP_RECVTTL</c>,
/// <c>IP_RECVTOS</c> (IPv4) and <c>IPV6_HOPLIMIT</c>, <c>IPV6_RECVTCLASS</c> (IPv6) on loopback; the values the
/// sender set are compared with the control messages received, and the receive loop is checked for allocations.
/// </summary>
internal sealed unsafe class RecvMsgProof : IProof
{
    private const int SentTtl = 42;
    private const int SentTos = 0x28; // DSCP AF11 (10) << 2, ECN 0
    private const int AllocationPackets = 2000;

    public string Name => "recvmsg";

    public bool Interactive => false;

    public Task<ProofResult> RunAsync(SpikeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var result = new ProofResult(Name, options.Label);
        result.Measure("Option numbers (ws2ipdef.h, SDK 10.0.19041.0)",
            $"IP_TOS={NativeMethods.IpTos}, IP_TTL={NativeMethods.IpTtl}, IP_RECVTTL={NativeMethods.IpRecvTtl}, IP_RECVTOS={NativeMethods.IpRecvTos}, IPV6_UNICAST_HOPS={NativeMethods.Ipv6UnicastHops}, IPV6_HOPLIMIT={NativeMethods.Ipv6HopLimit}, IPV6_TCLASS={NativeMethods.Ipv6Tclass}, IPV6_RECVTCLASS={NativeMethods.Ipv6RecvTclass}");
        var v4 = Probe(AddressFamily.InterNetwork, result);
        var v6 = Probe(AddressFamily.InterNetworkV6, result);
        result.Check("Ttl_LoopbackSentWithTtl42_Receives42", v4.Ttl == SentTtl, $"IPv4 received TTL {v4.Ttl?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none"}");
        result.Check("HopLimit_LoopbackSentWith42_Receives42", v6.Ttl == SentTtl, $"IPv6 received hop limit {v6.Ttl?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none"}");
        result.Check("Tos_LoopbackSentWith0x28_Receives0x28", v4.Tos == SentTos, $"IPv4 received TOS {Hex(v4.Tos)}, IPv6 traffic class {Hex(v6.Tos)}");
        result.Check("Allocation_WsaRecvMsgLoop_ZeroBytesPerPacket", v4.BytesPerPacket == 0 && v6.BytesPerPacket == 0, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"IPv4 {v4.BytesPerPacket:0.##} B, IPv6 {v6.BytesPerPacket:0.##} B per packet over {AllocationPackets}"));
        var ttlProven = v4.Ttl == SentTtl && v6.Ttl == SentTtl && v4.BytesPerPacket == 0 && v6.BytesPerPacket == 0;
        result.Note("Windows ignores IP_TOS / IPV6_TCLASS set by an unprivileged sender unless QoS policy allows it; the received TOS shows what actually went on the wire. Cross-machine (a router decrements TTL) needs two PCs.");
        result.Decide(ttlProven, ttlProven
            ? $"WSARecvMsg returns the received TTL / hop limit with 0 B/packet; TOS {(v4.Tos == SentTos ? "also arrives as sent" : "does not arrive as set by the sender")}. PRP 09 fills the P-8 TTL byte{(v4.Tos == SentTos ? " and TOS byte" : "; the TOS byte stays 0xFF unless PRP 09 proves the sender can set it")}."
            : "TTL / hop limit were not readable: PRP 09 leaves the P-8 bytes at 0xFF and omits the feature string.");
        return Task.FromResult(result);
    }

    private static string Hex(int? value) => value is { } v ? $"0x{v:X2}" : "none";

    private static (int? Ttl, int? Tos, double BytesPerPacket) Probe(AddressFamily family, ProofResult result)
    {
        var loopback = family == AddressFamily.InterNetwork ? IPAddress.Loopback : IPAddress.IPv6Loopback;
        var level = family == AddressFamily.InterNetwork ? 0 : 41;
        var familyName = family == AddressFamily.InterNetwork ? "IPv4" : "IPv6";
        using var receiver = new Socket(family, SocketType.Dgram, ProtocolType.Udp);
        using var sender = new Socket(family, SocketType.Dgram, ProtocolType.Udp);
        receiver.Bind(new IPEndPoint(loopback, 0));
        receiver.ReceiveTimeout = 2000;
        receiver.ReceiveBufferSize = 4 << 20;
        var one = BitConverter.GetBytes(1);
        receiver.SetRawSocketOption(level, family == AddressFamily.InterNetwork ? NativeMethods.IpRecvTtl : NativeMethods.Ipv6HopLimit, one);
        receiver.SetRawSocketOption(level, family == AddressFamily.InterNetwork ? NativeMethods.IpRecvTos : NativeMethods.Ipv6RecvTclass, one);
        sender.Ttl = SentTtl;
        try
        {
            sender.SetRawSocketOption(level, family == AddressFamily.InterNetwork ? NativeMethods.IpTos : NativeMethods.Ipv6Tclass, BitConverter.GetBytes(SentTos));
        }
        catch (SocketException ex)
        {
            result.Note($"{familyName}: setting TOS/traffic class on the sender failed: {ex.SocketErrorCode}");
        }

        sender.Connect(receiver.LocalEndPoint!);
        var recvMsg = LoadWsaRecvMsg(receiver);
        var payload = new byte[72];
        var data = (byte*)NativeMemory.Alloc(2048);
        var control = (byte*)NativeMemory.Alloc(512);
        var name = (byte*)NativeMemory.Alloc(64);
        var buffers = (WsaBuf*)NativeMemory.Alloc((nuint)sizeof(WsaBuf));
        var message = (WsaMsg*)NativeMemory.Alloc((nuint)sizeof(WsaMsg));
        try
        {
            int? ttl = null;
            int? tos = null;
            var seen = new List<string>();
            long startAlloc = 0;
            for (var i = 0; i < AllocationPackets; i++)
            {
                sender.Send(payload);
                buffers->Length = 2048;
                buffers->Buffer = data;
                message->Name = name;
                message->NameLength = 64;
                message->Buffers = buffers;
                message->BufferCount = 1;
                message->Control.Length = 512;
                message->Control.Buffer = control;
                message->Flags = 0;
                uint received;
                if (recvMsg(receiver.Handle, message, &received, 0, 0) != 0)
                {
                    throw new SocketException(NativeMethods.WSAGetLastError());
                }

                if (i == 0)
                {
                    ParseControl(control, (int)message->Control.Length, seen, ref ttl, ref tos);
                    startAlloc = GC.GetAllocatedBytesForCurrentThread();
                }
            }

            var bytesPerPacket = (double)(GC.GetAllocatedBytesForCurrentThread() - startAlloc) / (AllocationPackets - 1);
            result.Measure($"{familyName}: control messages (level/type/len = value)", seen.Count == 0 ? "none" : string.Join("; ", seen));
            return (ttl, tos, bytesPerPacket);
        }
        finally
        {
            NativeMemory.Free(data);
            NativeMemory.Free(control);
            NativeMemory.Free(name);
            NativeMemory.Free(buffers);
            NativeMemory.Free(message);
        }
    }

    private static void ParseControl(byte* control, int length, List<string> seen, ref int? ttl, ref int? tos)
    {
        var offset = 0;
        while (offset + 16 <= length)
        {
            var cmsgLength = (int)*(nuint*)(control + offset);
            var level = *(int*)(control + offset + 8);
            var type = *(int*)(control + offset + 12);
            if (cmsgLength < 16)
            {
                break;
            }

            var value = cmsgLength >= 20 ? *(int*)(control + offset + 16) : -1;
            seen.Add($"{level}/{type}/{cmsgLength} = {value}");
            if (type is NativeMethods.IpTtl or NativeMethods.IpRecvTtl)
            {
                ttl = value;
            }
            else if (type is NativeMethods.IpTos or NativeMethods.IpRecvTos or NativeMethods.Ipv6Tclass)
            {
                tos = value;
            }

            offset += (cmsgLength + 7) & ~7;
        }
    }

    private static delegate* unmanaged[Stdcall]<nint, WsaMsg*, uint*, nint, nint, int> LoadWsaRecvMsg(Socket socket)
    {
        var guid = NativeMethods.WsaIdWsaRecvMsg;
        nint function = 0;
        if (NativeMethods.WSAIoctl(socket.Handle, NativeMethods.SioGetExtensionFunctionPointer, &guid, (uint)sizeof(Guid), &function, (uint)sizeof(nint), out _, 0, 0) != 0)
        {
            throw new SocketException(NativeMethods.WSAGetLastError());
        }

        return (delegate* unmanaged[Stdcall]<nint, WsaMsg*, uint*, nint, nint, int>)function;
    }
}
