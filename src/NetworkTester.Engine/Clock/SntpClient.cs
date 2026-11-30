using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using NetworkTester.Domain;
using NetworkTester.Domain.Clock;
using NetworkTester.Engine.Timing;

namespace NetworkTester.Engine.Clock;

/// <summary>
/// An RFC 4330 SNTPv4 client (M-19 step 2): up to 3 queries from an ephemeral local port (never 123, G6) over a
/// connected UDP socket, 1 s each; the reply with the smallest delay wins. T4 is T1 plus the monotonic elapsed time, so
/// a wall-clock step during the query cannot corrupt it (G3). A reply counts only when it passes every G4 check; a
/// kiss-of-death ends the query at once. Offset = ((T2 − T1) + (T3 − T4)) / 2, bound = delay / 2.
/// </summary>
public sealed class SntpClient(TimeProvider time, IMonotonicClock clock) : ISntpQuery
{
    private const int PacketLength = 48;
    private const byte ClientRequest = 0x23; // LI 0, VN 4, mode 3
    private const int ServerMode = 4;
    private const int LeapAlarm = 3;
    private const int OriginateOffset = 24;
    private const int ReceiveOffset = 32;
    private const int TransmitOffset = 40;
    private const double NsPerMs = 1e6;
    private static readonly long s_maxOffsetNs = TimeSpan.FromDays(1).Ticks * TimeSpan.NanosecondsPerTick;

    /// <summary>Tests point it at a loopback fake; texts still say UDP 123.</summary>
    internal int ServerPort { get; init; } = NetworkTesterDefaults.SntpPort;

    public async Task<SntpQueryResult> QueryAsync(string server, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(server);
        var name = server.Trim();
        IPAddress address;
        try
        {
            address = await ResolveAsync(name, ct).ConfigureAwait(false) ?? throw new SocketException((int)SocketError.HostNotFound);
        }
        catch (SocketException)
        {
            return SntpQueryResult.Failed($"Could not find {name}.");
        }

        Reply? best = null;
        for (var attempt = 0; attempt < NetworkTesterDefaults.SntpAttempts; attempt++)
        {
            var outcome = await QueryOnceAsync(address, ct).ConfigureAwait(false);
            if (outcome.KissOfDeath)
            {
                return SntpQueryResult.Failed($"The time server {name} refused the query.");
            }

            if (outcome.Reply is { } reply && (best is null || reply.DelayNs < best.Value.DelayNs))
            {
                best = reply;
            }
        }

        if (best is not { } chosen)
        {
            return SntpQueryResult.Failed(string.Create(CultureInfo.InvariantCulture, $"Could not reach {name} (UDP {NetworkTesterDefaults.SntpPort})."));
        }

        return new SntpQueryResult(new SntpMeasurement(name, chosen.OffsetNs / NsPerMs, chosen.DelayNs / 2 / NsPerMs, chosen.SentUtc), null);
    }

    /// <summary>
    /// G4: mode 4, version 3 or 4, LI ≠ 3, stratum 1–15, the request's transmit timestamp echoed as originate, a
    /// non-zero transmit timestamp; stratum 0 that echoes the request is a kiss-of-death.
    /// </summary>
    internal static ReplyCheck Check(ReadOnlySpan<byte> request, ReadOnlySpan<byte> reply)
    {
        if (reply.Length < PacketLength)
        {
            return ReplyCheck.Invalid;
        }

        var mode = reply[0] & 0x7;
        var version = (reply[0] >> 3) & 0x7;
        var leap = reply[0] >> 6;
        var stratum = reply[1];
        // A kiss-of-death must echo our request too: a stale or forged stratum-0 datagram is ignored, not obeyed.
        if (mode != ServerMode || version is not (3 or 4)
            || !reply.Slice(OriginateOffset, NtpTimestamp.Length).SequenceEqual(request.Slice(TransmitOffset, NtpTimestamp.Length)))
        {
            return ReplyCheck.Invalid;
        }

        if (stratum == 0)
        {
            return ReplyCheck.KissOfDeath;
        }

        if (leap == LeapAlarm || stratum >= 16
            || BinaryPrimitives.ReadUInt64BigEndian(reply.Slice(TransmitOffset, NtpTimestamp.Length)) == 0)
        {
            return ReplyCheck.Invalid;
        }

        return ReplyCheck.Valid;
    }

    private static async Task<IPAddress?> ResolveAsync(string server, CancellationToken ct)
    {
        if (IPAddress.TryParse(server, out var literal))
        {
            return literal;
        }

        var addresses = await Dns.GetHostAddressesAsync(server, ct).ConfigureAwait(false);
        return addresses.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? addresses.FirstOrDefault();
    }

    private async Task<Attempt> QueryOnceAsync(IPAddress address, CancellationToken ct)
    {
        using var socket = new Socket(address.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
        var request = new byte[PacketLength];
        var reply = new byte[PacketLength];
        request[0] = ClientRequest;
        using var timeout = new CancellationTokenSource(NetworkTesterDefaults.SntpTimeout, time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, ct);
        try
        {
            await socket.ConnectAsync(new IPEndPoint(address, ServerPort), linked.Token).ConfigureAwait(false);
            var t1Wall = time.GetUtcNow();
            var t1Mono = clock.NowNs();
            var t1Ns = NtpTimestamp.ToUnixNs(t1Wall);
            NtpTimestamp.WriteUnixNs(request.AsSpan(TransmitOffset), t1Ns);
            await socket.SendAsync(request, SocketFlags.None, linked.Token).ConfigureAwait(false);
            while (true)
            {
                var received = await socket.ReceiveAsync(reply, SocketFlags.None, linked.Token).ConfigureAwait(false);
                var t4Ns = t1Ns + (clock.NowNs() - t1Mono);
                switch (Check(request, reply.AsSpan(0, received)))
                {
                    case ReplyCheck.KissOfDeath:
                        return new Attempt(null, KissOfDeath: true);
                    case ReplyCheck.Invalid:
                        // A stale or spoofed datagram: keep listening until this attempt's timeout.
                        continue;
                }

                var t2Ns = NtpTimestamp.ToUnixNs(reply.AsSpan(ReceiveOffset));
                var t3Ns = NtpTimestamp.ToUnixNs(reply.AsSpan(TransmitOffset));
                var offsetNs = ((t2Ns - t1Ns) + (t3Ns - t4Ns)) / 2;
                var delayNs = (t4Ns - t1Ns) - (t3Ns - t2Ns);
                if (delayNs < 0 || Math.Abs(offsetNs) > s_maxOffsetNs)
                {
                    continue;
                }

                return new Attempt(new Reply(offsetNs, delayNs, t1Wall), KissOfDeath: false);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new Attempt(null, KissOfDeath: false);
        }
        catch (SocketException)
        {
            // G7: an ICMP port-unreachable surfaces as ConnectionReset; any socket error is "no answer" for this attempt.
            return new Attempt(null, KissOfDeath: false);
        }
    }

    internal enum ReplyCheck
    {
        Valid,
        Invalid,
        KissOfDeath,
    }

    private readonly record struct Reply(long OffsetNs, long DelayNs, DateTimeOffset SentUtc);

    private readonly record struct Attempt(Reply? Reply, bool KissOfDeath);
}
