using System.Net.Sockets;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Runners.PathMtu;

/// <summary>
/// The initiator's forward transport: its own connected UDP socket (<see cref="IDatagramChannel"/>, DF on), acks read with
/// <c>Poll</c> slices of at most 50 ms (no timer) and checked by <see cref="MtuAckWriter.TryRead"/>: a stale, forged or
/// unrelated datagram is skipped. The <see cref="ProbeMac"/> is the search thread's own.
/// </summary>
internal sealed class ChannelMtuTransport(IDatagramChannel channel, SessionToken token, ProbeMac mac, IMonotonicClock clock) : IMtuTransport
{
    private const long PollSliceNs = 50_000_000;
    private const int NanosecondsPerMicrosecond = 1_000;

    private readonly byte[] _receive = GC.AllocateUninitializedArray<byte>(UdpDataPort.ReceiveBufferBytes);

    /// <summary>Datagrams that were not a valid ack of this session (bad MAC, wrong token or type).</summary>
    public long Rejected { get; private set; }

    public SocketError Send(ReadOnlySpan<byte> probe)
    {
        channel.Send(probe, out var error);
        return error;
    }

    public bool WaitAck(uint seq, ulong probeMac, long deadlineNs, out int receivedPayloadBytes, CancellationToken ct)
    {
        receivedPayloadBytes = 0;
        while (!ct.IsCancellationRequested)
        {
            var remaining = deadlineNs - clock.NowNs();
            if (remaining <= 0)
            {
                return false;
            }

            if (!channel.WaitReadable(ToMicroseconds(Math.Min(remaining, PollSliceNs))))
            {
                continue;
            }

            var length = channel.Receive(_receive, out var error);
            if (error != SocketError.Success || length <= 0)
            {
                continue;
            }

            if (!MtuAckWriter.TryRead(_receive.AsSpan(0, length), token, mac, out var ack))
            {
                Rejected++;
                continue;
            }

            if (ack.Seq == seq && ack.ProbeMac == probeMac)
            {
                receivedPayloadBytes = (int)Math.Min(ack.MtuAckReceivedBytes, int.MaxValue);
                return true;
            }
        }

        return false;
    }

    /// <summary>Rounded up, so a wait shorter than 1 µs still moves time on (never a busy loop of zero-length polls).</summary>
    internal static int ToMicroseconds(long ns) => (int)((ns + NanosecondsPerMicrosecond - 1) / NanosecondsPerMicrosecond);
}
