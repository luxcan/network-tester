using NetworkTester.Engine.HostMetrics;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Tests.Support.Timing;
using NetworkTester.Platform.Windows.Counters;

namespace NetworkTester.Engine.Tests.HostMetrics;

public sealed class PacingCpuMeterTests
{
    private const long Second = 1_000_000_000;

    private static readonly string[] s_pacingThreads = ["nt-echo-send", "nt-tput-send"];

    [Fact]
    public void Report_ThreadSpentHalfASecond_FiftyPercentOfOneCore()
    {
        var clock = new FakeClock();
        var cpu = new ScriptedThreadCpuTime();
        var meter = new PacingCpuMeter(cpu, clock);

        meter.ReportFromCurrentThread("nt-echo-send");
        meter.CurrentPercentOfOneCore().Should().Be(0, "the first report is the baseline");
        clock.AdvanceNs(Second);
        cpu.Ns = Second / 2;
        meter.ReportFromCurrentThread("nt-echo-send");

        meter.CurrentPercentOfOneCore().Should().BeApproximately(50, 1e-9);
    }

    [Fact]
    public void Current_ThreadSilentForThreeSeconds_NotCounted()
    {
        var clock = new FakeClock();
        var cpu = new ScriptedThreadCpuTime();
        var meter = new PacingCpuMeter(cpu, clock);
        meter.ReportFromCurrentThread("nt-tput-send");
        clock.AdvanceNs(Second);
        cpu.Ns = Second;
        meter.ReportFromCurrentThread("nt-tput-send");

        clock.AdvanceNs(3 * Second);

        meter.CurrentPercentOfOneCore().Should().Be(0, "a thread that stopped reporting is no longer spinning");
    }

    [Fact]
    public void Report_TwoThreads_Summed()
    {
        var clock = new FakeClock();
        var cpu = new ScriptedThreadCpuTime();
        var meter = new PacingCpuMeter(cpu, clock);
        using var step = new Barrier(3);
        var threads = s_pacingThreads.Select(name => new Thread(() =>
        {
            meter.ReportFromCurrentThread(name);
            step.SignalAndWait();   // both baselines taken
            step.SignalAndWait();   // the test moved the clock and the CPU on
            meter.ReportFromCurrentThread(name);
        })).ToList();
        threads.ForEach(t => t.Start());

        step.SignalAndWait();
        clock.AdvanceNs(Second);
        cpu.Ns = Second;
        step.SignalAndWait();
        threads.ForEach(t => t.Join());

        meter.CurrentPercentOfOneCore().Should().BeApproximately(200, 1e-9, "two threads each spinning a whole core");
    }

    [Fact]
    public void ThreadCpuTime_SpinningThread_GrowsAndNeverExceedsWallTime()
    {
        var cpu = new ThreadCpuTime();
        var before = cpu.CurrentThreadCpuNs();
        var started = Environment.TickCount64;
        while (Environment.TickCount64 - started < 100)
        {
            Thread.SpinWait(1_000);
        }

        var spent = cpu.CurrentThreadCpuNs() - before;

        spent.Should().BeGreaterThan(0);
        spent.Should().BeLessThan(2 * Second);
    }

    private sealed class ScriptedThreadCpuTime : IThreadCpuTime
    {
        public long Ns { get; set; }

        public long CurrentThreadCpuNs() => Ns;
    }
}
