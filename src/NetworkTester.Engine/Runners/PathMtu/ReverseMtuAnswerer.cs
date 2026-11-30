using System.Net.Sockets;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Runners.PathMtu;

/// <summary>
/// The initiator's half of the reverse search (responder → initiator, G6): it announces its endpoint with one floor-size
/// <c>Mtu</c> probe from its own connected socket (which also opens a NAT or firewall pinhole: no inbound rule needed),
/// then answers every valid <c>Mtu</c> probe of the responder with a 72-byte <c>MtuAck</c> carrying the received size.
/// A connected socket hears only the peer. It ends once the responder has been quiet for longer than its search can
/// still last (<see cref="MtuSearchMirror"/>: blackholed sizes never arrive here), at the budget, or on Stop (within 50 ms).
/// </summary>
internal sealed class ReverseMtuAnswerer(IDatagramChannel channel, SessionToken token, ProbeMac mac, MtuProbeWriter writer, IMonotonicClock clock)
{
    private const long PollSliceNs = 50_000_000;
    private readonly byte[] _receive = GC.AllocateUninitializedArray<byte>(UdpDataPort.ReceiveBufferBytes);
    private readonly byte[] _announce = GC.AllocateUninitializedArray<byte>(ProbeLimits.MtuMaxIPv4);
    private readonly byte[] _ack = new byte[ProbeLimits.MtuAckBytes];

    /// <summary>The responder acknowledged the announce, or its probes started arriving.</summary>
    public bool Announced { get; private set; }

    /// <summary>Datagrams that were not a valid probe or ack of this session.</summary>
    public long Rejected { get; private set; }

    /// <summary>Announces and acks this side failed to send (a local failure, so it is not mistaken for path loss).</summary>
    public long SendFailures { get; private set; }

    /// <summary>One step per answered probe (every one <c>Acked</c> from this side's view); empty when nothing came.</summary>
    public List<MtuProbeResult> Run(PathMtuSpec spec, uint announceSeq, long budgetNs, Action<MtuProbeResult>? onStep, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var steps = new List<MtuProbeResult>();
        var perTryNs = MtuProber.ToNs(spec.PerTryTimeout);
        var mirror = new MtuSearchMirror(spec, fragmentCheck: false);
        var startNs = clock.NowNs();
        var announceSize = spec.FloorBytes;
        var announceMac = 0UL;
        var announceTries = 0;
        var lastAnnounceNs = 0L;
        var lastHeardNs = -1L;
        var lastSize = -1;
        var tryOfSize = 0;
        while (!ct.IsCancellationRequested)
        {
            var now = clock.NowNs();
            if (now - startNs >= budgetNs || (lastHeardNs >= 0 && now - lastHeardNs > mirror.QuietWindowNs))
            {
                break;
            }

            if (!Announced && (announceTries == 0 || now - lastAnnounceNs >= perTryNs))
            {
                if (announceTries == spec.TriesPerSize)
                {
                    break;   // the responder never answered: there is no reverse search to answer
                }

                announceTries++;
                announceMac = writer.Write(_announce.AsSpan(0, announceSize), announceSeq, ProbeFlags.None, now);
                lastAnnounceNs = now;
                Send(_announce.AsSpan(0, announceSize));
            }

            var slice = Math.Min(PollSliceNs, budgetNs - (now - startNs));
            if (!channel.WaitReadable(ChannelMtuTransport.ToMicroseconds(slice)))
            {
                continue;
            }

            var length = channel.Receive(_receive, out var error);
            if (error != SocketError.Success || length <= 0)
            {
                continue;
            }

            var datagram = _receive.AsSpan(0, length);
            if (MtuAckWriter.TryRead(datagram, token, mac, out var ack))
            {
                Announced |= ack.Seq == announceSeq && ack.ProbeMac == announceMac;
                continue;
            }

            if (!IsResponderProbe(datagram, channel.Family, out var probe))
            {
                Rejected++;
                continue;
            }

            Announced = true;
            lastHeardNs = clock.NowNs();
            MtuAckWriter.Write(_ack, probe, length, mac);
            Send(_ack);
            mirror.OnArrival(length, noDf: false);
            tryOfSize = length == lastSize ? tryOfSize + 1 : 1;
            lastSize = length;
            var step = new MtuProbeResult(TestDirection.ResponderToInitiator, length, tryOfSize, Acked: true, LocalMessageSize: false, IcmpSeen: false, NoDf: false);
            steps.Add(step);
            onStep?.Invoke(step);
        }

        return steps;
    }

    private void Send(ReadOnlySpan<byte> datagram)
    {
        channel.Send(datagram, out var error);
        if (error != SocketError.Success)
        {
            SendFailures++;
        }
    }

    /// <summary>A probe of the responder's search: its type and size bounds (P-12.2), this session's token, a valid probe MAC.</summary>
    private bool IsResponderProbe(ReadOnlySpan<byte> datagram, AddressFamily family, out ProbeHeader probe)
    {
        if (!ProbeCodec.TryRead(datagram, out probe)
            || probe.Type != ProbeType.Mtu
            || (probe.Flags & ProbeFlags.IsReply) != 0
            || !ProbeLimits.IsValidLength(ProbeType.Mtu, family, datagram.Length)
            || !probe.Token.Equals(token))
        {
            return false;
        }

        return mac.VerifyProbeMac(datagram);
    }
}
