using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using NetworkTester.Spike.Interop;
using NetworkTester.Spike.Reporting;

namespace NetworkTester.Spike.Proofs;

/// <summary>
/// tcpinfo: the reverse-mode shape (the ACCEPTING side sends), reading <c>SIO_TCP_INFO</c> v0 and v1 and
/// <c>SIO_IDEAL_SEND_BACKLOG_QUERY</c> on the accepted sending socket every second, without admin.
/// </summary>
internal sealed unsafe class TcpInfoProof : IProof
{
    public string Name => "tcpinfo";

    public bool Interactive => false;

    public Task<ProofResult> RunAsync(SpikeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var result = new ProofResult(Name, options.Label);
        var v1Size = Marshal.SizeOf<TcpInfoV1>();
        var v0Size = (int)Marshal.OffsetOf<TcpInfoV1>(nameof(TcpInfoV1.SndLimTransRwin));
        result.Measure("Control codes (mstcpip.h / ws2ipdef.h)", $"SIO_TCP_INFO=0x{NativeMethods.SioTcpInfo:X8}, SIO_IDEAL_SEND_BACKLOG_QUERY=0x{NativeMethods.SioIdealSendBacklogQuery:X8}");
        result.Measure("Struct sizes (x64 managed layout)", $"TCP_INFO_v0 {v0Size} B (padded {(v0Size + 7) & ~7}), TCP_INFO_v1 {v1Size} B");
        result.Measure("Elevated", EnvironmentInfo.IsElevated() ? "yes" : "no");

        using var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        listener.Listen(1);
        using var client = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        client.Connect(listener.LocalEndPoint!);
        using var accepted = listener.Accept();
        var stop = false;
        var drain = new Thread(() =>
        {
            var buffer = new byte[64 * 1024];
            int n;
            do
            {
                n = client.Receive(buffer);
            }
            while (n > 0);
        })
        { IsBackground = true };
        drain.Start();
        var send = new Thread(() =>
        {
            var buffer = new byte[64 * 1024];
            while (!Volatile.Read(ref stop))
            {
                accepted.Send(buffer);
            }

            accepted.Shutdown(SocketShutdown.Send);
        })
        { IsBackground = true };
        send.Start();

        var v1Ok = false;
        var v0Ok = false;
        var stopwatch = Stopwatch.StartNew();
        for (var second = 1; second <= 3; second++)
        {
            Thread.Sleep(1000);
            var (v1Code, v1Bytes, info) = Query(accepted, 1, v1Size);
            var (v0Code, v0Bytes, _) = Query(accepted, 0, v1Size);
            ulong backlog = 0;
            var backlogCode = NativeMethods.WSAIoctl(accepted.Handle, NativeMethods.SioIdealSendBacklogQuery, null, 0, &backlog, sizeof(uint), out _, 0, 0);
            var backlogText = backlogCode == 0 ? $"{(uint)backlog} B" : $"error {NativeMethods.WSAGetLastError()}";
            result.Measure($"t={second}s v1", v1Code == 0
                ? $"{v1Bytes} B: RTT {info.RttUs} µs, min RTT {info.MinRttUs} µs, cwnd {info.Cwnd}, in flight {info.BytesInFlight}, out {info.BytesOut}, retrans {info.BytesRetrans}, timeouts {info.TimeoutEpisodes}, sndlim rwin/cwnd/snd ms {info.SndLimTimeRwin}/{info.SndLimTimeCwnd}/{info.SndLimTimeSnd}"
                : $"error {v1Code}");
            result.Measure($"t={second}s v0", v0Code == 0 ? $"{v0Bytes} B" : $"error {v0Code}");
            result.Measure($"t={second}s ideal send backlog", backlogText);
            v1Ok = v1Code == 0 && v1Bytes == v1Size && info.RttUs > 0;
            v0Ok = v0Code == 0;
        }

        Volatile.Write(ref stop, true);
        send.Join();
        drain.Join();
        result.Measure("Seconds sampled", stopwatch.Elapsed.TotalSeconds, "0.0");
        result.Check("Read_OnAcceptedSendingSocket_ReturnsV1", v1Ok, $"struct {v1Size} B returned, RTT > 0");
        result.Check("Read_OnAcceptedSendingSocket_ReturnsV0", v0Ok, "version 0 accepted");
        result.Note("Loopback RTT is in the tens of microseconds; a cross-machine run shows real RTT and retransmissions.");
        result.Decide(v1Ok, v1Ok
            ? "SIO_TCP_INFO v1 is readable on the accepted sending socket without admin: PRP 10 reports sender stats for both directions."
            : "SIO_TCP_INFO v1 not readable: PRP 10 omits sender stats and badges \"TCP stats unavailable\".");
        return Task.FromResult(result);
    }

    private static (int Code, uint Bytes, TcpInfoV1 Info) Query(Socket socket, uint version, int size)
    {
        TcpInfoV1 info = default;
        var code = NativeMethods.WSAIoctl(socket.Handle, NativeMethods.SioTcpInfo, &version, sizeof(uint), &info, (uint)size, out var bytes, 0, 0);
        return (code == 0 ? 0 : NativeMethods.WSAGetLastError(), bytes, info);
    }
}
