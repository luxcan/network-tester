using System.Buffers.Binary;
using System.ComponentModel;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime;
using System.Windows;
using NetworkTester.Spike.Interop;
using NetworkTester.Spike.Measurement;
using NetworkTester.Spike.Reporting;

namespace NetworkTester.Spike.Proofs;

/// <summary>
/// pacing: loopback UDP echo at 50, 1,000 and 5,000 pps, waitable timer + spin, send / receive / echo on their own
/// threads at <see cref="ThreadPriority.Highest"/>, in three window states (G6) and with SustainedLowLatency on/off.
/// </summary>
internal sealed class PacingProof : IProof
{
    private const int WarmupPackets = 200;
    private const int ProbeBytes = 72;
    private const long BarNs = 200_000;

    public string Name => "pacing";

    public bool Interactive => false;

    public async Task<ProofResult> RunAsync(SpikeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var result = new ProofResult(Name, options.Label);
        var seconds = options.Seconds ?? 30;
        result.Measure("Seconds per run", seconds);
        // SpinNs 0 = the FEATURES 2.3.0 rule min(1 ms, 20 % of the interval); 1 ms = the fixed-window variant.
        (string State, WindowState Window, bool OptOut, int Pps, bool LowLatency, long SpinNs)[] scenarios =
        [
            ("foreground", WindowState.Normal, false, 50, true, 0),
            ("foreground", WindowState.Normal, false, 1000, true, 0),
            ("foreground", WindowState.Normal, false, 5000, true, 0),
            ("minimised", WindowState.Minimized, false, 50, true, 0),
            ("minimised", WindowState.Minimized, false, 1000, true, 0),
            ("minimised", WindowState.Minimized, false, 5000, true, 0),
            ("minimised+opt-out", WindowState.Minimized, true, 50, true, 0),
            ("minimised+opt-out", WindowState.Minimized, true, 1000, true, 0),
            ("minimised+opt-out", WindowState.Minimized, true, 5000, true, 0),
            ("foreground, SustainedLowLatency off", WindowState.Normal, false, 1000, false, 0),
            ("foreground, 1 ms spin window", WindowState.Normal, false, 1000, true, 1_000_000),
            ("foreground, 1 ms spin window", WindowState.Normal, false, 5000, true, 1_000_000),
            ("minimised+opt-out, 1 ms spin window", WindowState.Minimized, true, 1000, true, 1_000_000),
        ];

        var originalMode = GCSettings.LatencyMode;
        var barMet = true;
        var fixedSpinBarMet = true;
        var zeroAllocation = true;
        var zeroGcWithLowLatency = true;
        using (var window = new MinimisedWindow())
        {
            foreach (var (state, windowState, optOut, pps, lowLatency, spinOverrideNs) in scenarios)
            {
                cancellationToken.ThrowIfCancellationRequested();
                window.SetState(windowState);
                SetThrottling(optOut);
                GCSettings.LatencyMode = lowLatency ? GCLatencyMode.SustainedLowLatency : GCLatencyMode.Interactive;
                await Task.Delay(1000, cancellationToken);
                Console.WriteLine($"  {state} at {pps} pps for {seconds} s ...");
                var run = RunOnce(pps, seconds, spinOverrideNs);
                var key = $"{state} @ {pps} pps";
                result.Measure($"{key}: send error p50/p99/max µs",
                    $"{Percentiles.Micros(run.SendErrorP50Ns)} / {Percentiles.Micros(run.SendErrorP99Ns)} / {Percentiles.Micros(run.SendErrorMaxNs)}");
                result.Measure($"{key}: RTT p50/p99/max µs",
                    $"{Percentiles.Micros(run.RttP50Ns)} / {Percentiles.Micros(run.RttP99Ns)} / {Percentiles.Micros(run.RttMaxNs)}");
                result.Measure($"{key}: timer wake lateness p50/p99 µs", $"{Percentiles.Micros(run.TimerLateP50Ns)} / {Percentiles.Micros(run.TimerLateP99Ns)}");
                result.Measure($"{key}: sent/received, drift flags", $"{run.Sent}/{run.Received}, {run.DriftFlags}");
                result.Measure($"{key}: B/packet send/receive/echo", string.Create(CultureInfo.InvariantCulture, $"{run.SendBytesPerPacket:0.#####} / {run.ReceiveBytesPerPacket:0.#####} / {run.EchoBytesPerPacket:0.#####} (total send {run.SendBytesPerPacket * (run.Sent - Math.Min(WarmupPackets, run.Sent / 2)):0} B)"));
                result.Measure($"{key}: GCs gen0/1/2", $"{run.Gen0Collections}/{run.Gen1Collections}/{run.Gen2Collections}");
                result.Measure($"{key}: pacing thread CPU %", run.PacingThreadCpuPercent, "0.0");
                result.Measure($"{key}: window state seen", window.State);

                if (pps <= 1000 && lowLatency && state is "foreground" or "minimised+opt-out" && run.SendErrorP99Ns > BarNs)
                {
                    barMet = false;
                }

                if (spinOverrideNs > 0 && pps <= 1000 && run.SendErrorP99Ns > BarNs)
                {
                    fixedSpinBarMet = false;
                }

                // The smallest .NET object is 24 B, so an average below 1 B/packet is a one-off, never a per-packet allocation.
                zeroAllocation &= !(run.SendBytesPerPacket >= 1 || run.ReceiveBytesPerPacket >= 1 || run.EchoBytesPerPacket >= 1);
                zeroGcWithLowLatency &= !lowLatency || run.Gen0Collections == 0;
            }
        }

        SetThrottling(optOut: false);
        GCSettings.LatencyMode = originalMode;
        result.Check("Allocation_SteadyState_ZeroBytesPerPacket", zeroAllocation, "send, receive and echo threads after 200 warm-up packets, every run: below 1 B/packet (no per-packet object; a one-off allocation averages out)");
        result.Check("SendError_P99_AtMost200us_ForegroundAndOptOut", barMet, "50 and 1,000 pps, foreground and minimised + opt-out");
        result.Check("Gc_Gen0_ZeroWithSustainedLowLatency", zeroGcWithLowLatency, "every run with SustainedLowLatency");
        result.Check("SendError_P99_AtMost200us_With1msSpinWindow", fixedSpinBarMet, "1,000 pps with a fixed 1 ms spin window, foreground and minimised + opt-out");
        result.Note("No batching at any rate: one wait per packet (the PRP's 'batching from 500 pps' is left to PRP 09). The timer is not armed when the next slot is already inside the spin window; a late slot is sent at once and counted as drift.");
        result.Note("Window 'foreground' = WindowState.Normal + Activate(); Windows may still keep another app in the foreground (foreground lock). Battery runs need a laptop on battery, done by the user.");
        result.Decide(barMet && zeroAllocation && zeroGcWithLowLatency,
            barMet
                ? "Waitable timer + spin meets p99 <= 0.2 ms at 50 and 1,000 pps foreground and minimised + opt-out."
                : fixedSpinBarMet
                    ? "The 20 %-of-interval spin window misses the bar at 1,000 pps because the high-resolution timer wakes later than 0.2 ms; a fixed 1 ms spin window meets it. PRP 09 uses spin = min(1 ms, interval) and records the measured floor."
                    : "The p99 bar was missed in at least one required state even with a 1 ms spin window: PRP 09 records the measured floor.");
        return result;
    }

    private static void SetThrottling(bool optOut)
    {
        var state = new ProcessPowerThrottlingState
        {
            Version = NativeMethods.ProcessPowerThrottlingCurrentVersion,
            ControlMask = optOut ? NativeMethods.ProcessPowerThrottlingExecutionSpeed | NativeMethods.ProcessPowerThrottlingIgnoreTimerResolution : 0,
            StateMask = 0,
        };
        if (!NativeMethods.SetProcessInformation(NativeMethods.GetCurrentProcess(), NativeMethods.ProcessPowerThrottling, ref state, 12))
        {
            throw new Win32Exception();
        }
    }

    private static PacingRun RunOnce(int pps, int seconds, long spinOverrideNs)
    {
        var total = pps * seconds;
        var warmup = Math.Min(WarmupPackets, total / 2);
        var sendErrors = new long[total];
        var timerLate = new long[total];
        var rtts = new long[total];
        Array.Fill(rtts, -1);
        using var echo = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        using var initiator = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        echo.ReceiveBufferSize = 4 << 20;
        initiator.ReceiveBufferSize = 4 << 20;
        echo.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        initiator.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        initiator.Connect(echo.LocalEndPoint!);
        echo.ReceiveTimeout = 1000;
        initiator.ReceiveTimeout = 1000;

        var stop = false;
        var received = 0;
        double receiveBytes = 0;
        double echoBytes = 0;
        var echoThread = new Thread(() => echoBytes = EchoLoop(echo, warmup, () => Volatile.Read(ref stop))) { Priority = ThreadPriority.Highest, IsBackground = true };
        var receiveThread = new Thread(() =>
        {
            var buffer = new byte[2048];
            long startAlloc = 0;
            long lastAlloc = 0;
            var count = 0;
            while (!Volatile.Read(ref stop))
            {
                int n;
                try
                {
                    n = initiator.Receive(buffer);
                }
                catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TimedOut)
                {
                    continue;
                }

                var now = MonotonicNs.Now();
                if (n < 16)
                {
                    continue;
                }

                var seq = BinaryPrimitives.ReadInt32BigEndian(buffer);
                if ((uint)seq < (uint)total)
                {
                    rtts[seq] = now - BinaryPrimitives.ReadInt64BigEndian(buffer.AsSpan(8));
                }

                count++;
                if (count == warmup)
                {
                    startAlloc = GC.GetAllocatedBytesForCurrentThread();
                }

                lastAlloc = GC.GetAllocatedBytesForCurrentThread();
                Volatile.Write(ref received, count);
            }

            receiveBytes = count > warmup ? (double)(lastAlloc - startAlloc) / (count - warmup) : double.NaN;
        })
        { Priority = ThreadPriority.Highest, IsBackground = true };

        double sendBytes = 0;
        double cpuPercent = 0;
        var gen0 = GC.CollectionCount(0);
        var gen1 = GC.CollectionCount(1);
        var gen2 = GC.CollectionCount(2);
        var sendThread = new Thread(() =>
        {
            using var waiter = new HighResolutionWaiter();
            var buffer = new byte[ProbeBytes];
            var intervalNs = 1_000_000_000L / pps;
            var spinNs = spinOverrideNs > 0 ? Math.Min(spinOverrideNs, intervalNs) : Math.Min(1_000_000L, intervalNs / 5);
            var cpuStart = ThreadCpu.CurrentNs();
            var wallStart = MonotonicNs.Now();
            var next = wallStart + intervalNs;
            long startAlloc = 0;
            for (var i = 0; i < total; i++)
            {
                if (i == warmup)
                {
                    startAlloc = GC.GetAllocatedBytesForCurrentThread();
                }

                waiter.WaitUntil(next, spinNs);
                timerLate[i] = waiter.LastTimerLateNs;
                var sendAt = MonotonicNs.Now();
                BinaryPrimitives.WriteInt32BigEndian(buffer, i);
                BinaryPrimitives.WriteInt64BigEndian(buffer.AsSpan(8), sendAt);
                initiator.Send(buffer.AsSpan());
                sendErrors[i] = sendAt - next;
                next += intervalNs;
            }

            var endAlloc = GC.GetAllocatedBytesForCurrentThread();
            sendBytes = (double)(endAlloc - startAlloc) / (total - warmup);
            cpuPercent = 100.0 * (ThreadCpu.CurrentNs() - cpuStart) / (MonotonicNs.Now() - wallStart);
        })
        { Priority = ThreadPriority.Highest, IsBackground = true };

        echoThread.Start();
        receiveThread.Start();
        sendThread.Start();
        sendThread.Join();
        var deadline = MonotonicNs.Now() + 1_000_000_000L;
        while (Volatile.Read(ref received) < total && MonotonicNs.Now() < deadline)
        {
            Thread.Sleep(10);
        }

        var gcs = (GC.CollectionCount(0) - gen0, GC.CollectionCount(1) - gen1, GC.CollectionCount(2) - gen2);
        Volatile.Write(ref stop, true);
        receiveThread.Join();
        echoThread.Join();

        var intervalNs = 1_000_000_000L / pps;
        var driftLimit = Math.Max(intervalNs / 10, 1_000_000L);
        var errors = Percentiles.Sorted(sendErrors, total);
        var late = timerLate.Where(t => t >= 0).ToArray();
        Array.Sort(late);
        var measured = rtts.Where(r => r >= 0).ToArray();
        Array.Sort(measured);
        return new PacingRun(
            pps,
            total,
            measured.Length,
            Percentiles.NearestRank(errors, 50),
            Percentiles.NearestRank(errors, 99),
            errors[^1],
            Percentiles.NearestRank(measured, 50),
            Percentiles.NearestRank(measured, 99),
            measured.Length > 0 ? measured[^1] : 0,
            sendErrors.Count(e => Math.Abs(e) > driftLimit),
            Percentiles.NearestRank(late, 50),
            Percentiles.NearestRank(late, 99),
            sendBytes,
            receiveBytes,
            echoBytes,
            gcs.Item1,
            gcs.Item2,
            gcs.Item3,
            cpuPercent);
    }

    private static double EchoLoop(Socket echo, int warmup, Func<bool> stopped)
    {
        var buffer = new byte[2048];
        var from = new SocketAddress(AddressFamily.InterNetwork);
        long startAlloc = 0;
        long lastAlloc = 0;
        var count = 0;
        while (!stopped())
        {
            int n;
            try
            {
                n = echo.ReceiveFrom(buffer, SocketFlags.None, from);
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TimedOut)
            {
                continue;
            }

            echo.SendTo(buffer.AsSpan(0, n), SocketFlags.None, from);
            count++;
            if (count == warmup)
            {
                startAlloc = GC.GetAllocatedBytesForCurrentThread();
            }

            lastAlloc = GC.GetAllocatedBytesForCurrentThread();
        }

        return count > warmup ? (double)(lastAlloc - startAlloc) / (count - warmup) : double.NaN;
    }
}
