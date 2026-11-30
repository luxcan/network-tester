using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Timing;

namespace NetworkTester.Engine.HostMetrics;

/// <summary>
/// The CPU the tool's own pacing threads spend (FEATURES 2.3.0, PRP 13 G5). They spin by design, so their core reads
/// near 100 %: each pacing loop ("nt-echo-send", "nt-tput-send") reports its own thread time about once a second and
/// the sampler reads the sum of the latest per-thread rates, which the CPU-bound badge takes out of the busiest core.
/// Reading does not consume anything, so every run's sampler sees the same figure. One per engine; thread-safe.
/// </summary>
public sealed class PacingCpuMeter
{
    private const double PercentPerUnit = 100;
    private const long FreshForNs = 2_000_000_000;
    private const long ForgetAfterNs = 10_000_000_000;

    private readonly IThreadCpuTime _threadCpu;
    private readonly IMonotonicClock _clock;
    private readonly Lock _lock = new();
    private readonly Dictionary<int, ThreadEntry> _threads = [];

    public PacingCpuMeter(IThreadCpuTime threadCpu, IMonotonicClock clock)
    {
        ArgumentNullException.ThrowIfNull(threadCpu);
        ArgumentNullException.ThrowIfNull(clock);
        _threadCpu = threadCpu;
        _clock = clock;
    }

    /// <summary>
    /// Called by a pacing loop on its own thread about once a second. The first call of a thread sets its baseline;
    /// each later one records the thread's CPU as % of one core since the previous call. Allocation-free after the first.
    /// <paramref name="threadName"/> names the loop that reports (it must be one of the named pacing threads).
    /// </summary>
    public void ReportFromCurrentThread(string threadName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(threadName);
        var cpuNs = _threadCpu.CurrentThreadCpuNs();
        var nowNs = _clock.NowNs();
        var id = Environment.CurrentManagedThreadId;
        lock (_lock)
        {
            if (!_threads.TryGetValue(id, out var entry))
            {
                _threads[id] = new ThreadEntry { CpuNs = cpuNs, AtNs = nowNs, ReportedNs = nowNs };
                return;
            }

            var wallNs = nowNs - entry.AtNs;
            if (wallNs > 0)
            {
                entry.RatePct = Math.Max(0, cpuNs - entry.CpuNs) * PercentPerUnit / wallNs;
                entry.HasRate = true;
            }

            entry.CpuNs = cpuNs;
            entry.AtNs = nowNs;
            entry.ReportedNs = nowNs;
        }
    }

    /// <summary>
    /// The pacing threads' CPU now, as % of one core (two spinning threads read about 200): the sum of the latest rate of
    /// every thread that reported within the last 2 s. Threads silent for 10 s are forgotten.
    /// </summary>
    public double CurrentPercentOfOneCore()
    {
        var nowNs = _clock.NowNs();
        lock (_lock)
        {
            var total = 0.0;
            List<int>? stale = null;
            foreach (var (id, entry) in _threads)
            {
                var age = nowNs - entry.ReportedNs;
                if (age > ForgetAfterNs)
                {
                    (stale ??= []).Add(id);
                }
                else if (entry.HasRate && age <= FreshForNs)
                {
                    total += entry.RatePct;
                }
            }

            foreach (var id in stale ?? [])
            {
                _threads.Remove(id);
            }

            return total;
        }
    }

    private sealed class ThreadEntry
    {
        public long CpuNs { get; set; }

        public long AtNs { get; set; }

        public long ReportedNs { get; set; }

        public double RatePct { get; set; }

        public bool HasRate { get; set; }
    }
}
