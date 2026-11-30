using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using NetworkTester.Spike.Measurement;
using NetworkTester.Spike.Reporting;

namespace NetworkTester.Spike.Proofs;

/// <summary>
/// tcp-stream: loopback TCP with 1 and 4 streams, unpaced (the ceiling) and paced at 100 / 500 Mbit/s by a 2 ms
/// token bucket (waitable timer + spin per refill).
/// </summary>
internal sealed class TcpStreamProof : IProof
{
    private const int ChunkBytes = 64 * 1024;
    private const long RefillNs = 2_000_000;

    public string Name => "tcp-stream";

    public bool Interactive => false;

    public Task<ProofResult> RunAsync(SpikeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var result = new ProofResult(Name, options.Label);
        var seconds = Math.Min(options.Seconds ?? 5, 5);
        result.Measure("Seconds per run", seconds);
        var pacedWithinBar = true;
        foreach (var streams in new[] { 1, 4 })
        {
            foreach (var mbps in new long[] { 0, 100, 500 })
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (gbps, cpu) = Run(streams, mbps, seconds);
                var key = $"{streams} stream(s), {(mbps == 0 ? "unpaced" : $"paced {mbps} Mbit/s")}";
                result.Measure($"{key}: Gbit/s", gbps, "0.000");
                result.Measure($"{key}: process CPU % of all cores", cpu, "0.0");
                if (mbps > 0)
                {
                    var error = 100.0 * ((gbps * 1000.0) - mbps) / mbps;
                    result.Measure($"{key}: rate error %", error, "0.00");
                    if (mbps == 100 && Math.Abs(error) > 2.0)
                    {
                        pacedWithinBar = false;
                    }
                }
            }
        }

        result.Check("Paced_100Mbit_ErrorAtMost2Percent", pacedWithinBar, "1 and 4 streams, receiver-side rate over the run");
        result.Decide(pacedWithinBar, pacedWithinBar
            ? "A 2 ms token bucket paces loopback TCP within 2 % at 100 Mbit/s; the unpaced rows are this PC's loopback ceiling (self-test, PRP 13)."
            : "Paced error above 2 % at 100 Mbit/s: PRP 10 must measure its own pacing error and badge it.");
        return Task.FromResult(result);
    }

    private static (double Gbps, double CpuPercent) Run(int streams, long mbps, int seconds)
    {
        using var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        listener.Listen(streams);
        var clients = new List<Socket>();
        var servers = new List<Socket>();
        for (var i = 0; i < streams; i++)
        {
            var client = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            client.Connect(listener.LocalEndPoint!);
            clients.Add(client);
            servers.Add(listener.Accept());
        }

        var received = new long[streams];
        var lastByteNs = new long[streams];
        var process = Process.GetCurrentProcess();
        var cpuStart = process.TotalProcessorTime;
        var start = MonotonicNs.Now();
        var durationNs = seconds * 1_000_000_000L;
        var bytesPerRefill = mbps == 0 ? 0 : mbps * 1_000_000L / 8 / streams * RefillNs / 1_000_000_000L;

        var receivers = servers.Select((socket, index) => new Thread(() =>
        {
            var buffer = new byte[ChunkBytes];
            int n;
            while ((n = socket.Receive(buffer)) > 0)
            {
                received[index] += n;
                lastByteNs[index] = MonotonicNs.Now();
            }
        })
        { IsBackground = true, Priority = ThreadPriority.AboveNormal }).ToList();

        var senders = clients.Select(socket => new Thread(() =>
        {
            var buffer = new byte[ChunkBytes];
            Random.Shared.NextBytes(buffer);
            using var waiter = new HighResolutionWaiter();
            var end = start + durationNs;
            if (bytesPerRefill == 0)
            {
                while (MonotonicNs.Now() < end)
                {
                    socket.Send(buffer);
                }
            }
            else
            {
                for (var slot = start; slot < end; slot += RefillNs)
                {
                    waiter.WaitUntil(slot, Math.Min(1_000_000L, RefillNs / 5));
                    var budget = bytesPerRefill;
                    while (budget > 0)
                    {
                        var chunk = (int)Math.Min(budget, ChunkBytes);
                        socket.Send(buffer.AsSpan(0, chunk));
                        budget -= chunk;
                    }
                }
            }

            socket.Shutdown(SocketShutdown.Send);
        })
        { IsBackground = true, Priority = ThreadPriority.Highest }).ToList();

        receivers.ForEach(t => t.Start());
        senders.ForEach(t => t.Start());
        senders.ForEach(t => t.Join());
        receivers.ForEach(t => t.Join());
        var cpu = (process.TotalProcessorTime - cpuStart).TotalMilliseconds * 1_000_000.0;
        var elapsed = Math.Max(lastByteNs.Max() - start, 1);
        foreach (var socket in clients.Concat(servers))
        {
            socket.Dispose();
        }

        var gbps = received.Sum() * 8.0 / elapsed;
        return (gbps, 100.0 * cpu / elapsed / Environment.ProcessorCount);
    }
}
