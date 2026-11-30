using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using NetworkTester.Spike.Reporting;

namespace NetworkTester.Spike.Proofs;

/// <summary>
/// sntp: an RFC 4330 client query (UDP 123) to the server Windows is configured to use (registry, or the logon
/// domain controller under NT5DS). Offset = ((T2 - T1) + (T3 - T4)) / 2; the bound is half the round trip.
/// </summary>
internal sealed class SntpProof : IProof
{
    private const int Queries = 4;
    private static readonly DateTime s_ntpEpoch = new(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan s_saneOffset = TimeSpan.FromDays(1);

    public string Name => "sntp";

    public bool Interactive => false;

    public async Task<ProofResult> RunAsync(SpikeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var result = new ProofResult(Name, options.Label);
        var configuration = TimeConfiguration.Read();
        result.Measure("Configured", $"{configuration.Type}, server {configuration.DisplayServer}");
        if (configuration.Server is null)
        {
            result.Decide(false, "No server configured (NoSync or no logon server): PRP 12 shows Amber \"Unverified\".");
            return result;
        }

        IPAddress[] addresses;
        try
        {
            addresses = await Dns.GetHostAddressesAsync(configuration.Server, AddressFamily.InterNetwork, cancellationToken);
        }
        catch (SocketException ex)
        {
            result.Decide(false, $"The configured server does not resolve ({ex.SocketErrorCode}): PRP 12 shows Amber \"Unverified\".");
            return result;
        }

        var replies = 0;
        foreach (var address in addresses.Take(1))
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { ReceiveTimeout = 3000 };
            socket.Connect(new IPEndPoint(address, 123));
            for (var i = 0; i < Queries; i++)
            {
                var request = new byte[48];
                request[0] = 0x23; // LI 0, VN 4, Mode 3 (client)
                var t1 = DateTime.UtcNow;
                var stopwatch = Stopwatch.StartNew();
                WriteTimestamp(request.AsSpan(40), t1);
                socket.Send(request);
                var reply = new byte[48];
                try
                {
                    if (socket.Receive(reply) < 48)
                    {
                        continue;
                    }
                }
                catch (SocketException ex) when (ex.SocketErrorCode is SocketError.TimedOut or SocketError.ConnectionReset)
                {
                    result.Measure($"Query {i + 1}", $"no reply ({ex.SocketErrorCode})");
                    continue;
                }

                var roundTrip = stopwatch.Elapsed;
                var t4 = t1 + roundTrip;
                var t2 = ReadTimestamp(reply.AsSpan(32));
                var t3 = ReadTimestamp(reply.AsSpan(40));
                var offset = ((t2 - t1) + (t3 - t4)) / 2;
                var delay = roundTrip - (t3 - t2);
                var stratum = reply[1];
                var mode = reply[0] & 0x7;
                var rejected = Rejection(request, reply, offset);
                // measurement.md M-19: bound = ± (round trip / 2); the RFC 4330 delay (server time removed) is shown beside it.
                result.Measure($"Query {i + 1}", string.Create(CultureInfo.InvariantCulture,
                    $"offset {offset.TotalMilliseconds:0.000} ms ± {roundTrip.TotalMilliseconds / 2:0.000} ms, round trip {roundTrip.TotalMilliseconds:0.000} ms, RFC 4330 delay {delay.TotalMilliseconds:0.000} ms, stratum {stratum}, mode {mode}, {rejected ?? "valid"}"));
                if (rejected is null)
                {
                    replies++;
                }

                await Task.Delay(500, cancellationToken);
            }
        }

        result.Measure("Valid replies", $"{replies} of {Queries}");
        result.Check("Sntp_ConfiguredServer_RepliesWithSaneOffset", replies > 0, "outbound UDP 123 reachable; a reply counts only with mode 4, LI != 3, stratum 1-15, the originate timestamp echoed, a non-zero transmit timestamp and |offset| <= 1 day");
        result.Decide(replies > 0, replies > 0
            ? "RFC 4330 SNTP to the configured server works without admin: PRP 12 cross-checks the Windows view with it."
            : "No SNTP reply (UDP 123 blocked or server silent): PRP 12 shows Amber \"Unverified\".");
        return result;
    }

    /// <summary>RFC 4330 section 5 checks on a server reply; null when the reply is valid, else the first failed check.</summary>
    private static string? Rejection(ReadOnlySpan<byte> request, ReadOnlySpan<byte> reply, TimeSpan offset)
    {
        var stratum = reply[1];
        if ((reply[0] & 0x7) != 4)
        {
            return "rejected: mode is not 4 (server)";
        }

        if (reply[0] >> 6 == 3)
        {
            return "rejected: leap indicator 3 (server not synchronised)";
        }

        if (stratum is 0 or >= 16)
        {
            return $"rejected: stratum {stratum} (kiss-of-death or unsynchronised)";
        }

        if (!reply[24..32].SequenceEqual(request[40..48]))
        {
            return "rejected: originate timestamp does not echo the request";
        }

        if (BinaryPrimitives.ReadUInt64BigEndian(reply[40..48]) == 0)
        {
            return "rejected: transmit timestamp is zero";
        }

        return offset.Duration() > s_saneOffset ? "rejected: offset larger than one day" : null;
    }

    private static void WriteTimestamp(Span<byte> target, DateTime utc)
    {
        var ticks = (utc - s_ntpEpoch).Ticks;
        var seconds = (ulong)(ticks / TimeSpan.TicksPerSecond);
        var fraction = (ulong)(ticks % TimeSpan.TicksPerSecond) * 0x1_0000_0000UL / TimeSpan.TicksPerSecond;
        BinaryPrimitives.WriteUInt32BigEndian(target, (uint)seconds);
        BinaryPrimitives.WriteUInt32BigEndian(target[4..], (uint)fraction);
    }

    private static DateTime ReadTimestamp(ReadOnlySpan<byte> source)
    {
        var seconds = BinaryPrimitives.ReadUInt32BigEndian(source);
        var fraction = BinaryPrimitives.ReadUInt32BigEndian(source[4..]);
        return s_ntpEpoch.AddTicks((seconds * TimeSpan.TicksPerSecond) + (long)(fraction * (ulong)TimeSpan.TicksPerSecond >> 32));
    }
}
