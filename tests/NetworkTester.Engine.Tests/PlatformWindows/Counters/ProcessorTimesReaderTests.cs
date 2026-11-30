using NetworkTester.Platform.Windows.Counters;
using NetworkTester.Platform.Windows.Interop;

namespace NetworkTester.Engine.Tests.PlatformWindows.Counters;

public sealed class ProcessorTimesReaderTests
{
    [Theory]
    [InlineData(900, 1_000, 0, 10)]      // kernel 1,000 of which 900 idle: 100 of 1,000 busy
    [InlineData(250, 500, 500, 75)]      // 250 idle of 1,000 total
    [InlineData(1_000, 1_000, 0, 0)]     // all idle
    [InlineData(0, 0, 1_000, 100)]       // all user time
    [InlineData(0, 0, 0, 0)]             // no time passed
    public void BusyPercent_KernelIncludesIdle_ComputedCorrectly(long idle, long kernel, long user, double expected)
    {
        ProcessorTimesReader.BusyPercent(idle, kernel, user).Should().BeApproximately(expected, 1e-9, "G2: kernel time already includes idle time");
    }

    [Fact]
    public void BusyPercents_TwoReads_OnePerCore()
    {
        HostMetricsNativeMethods.ProcessorPerformance[] before = [new() { IdleTime = 100, KernelTime = 200, UserTime = 0 }, new() { IdleTime = 0, KernelTime = 0, UserTime = 0 }];
        HostMetricsNativeMethods.ProcessorPerformance[] after = [new() { IdleTime = 1_000, KernelTime = 1_200, UserTime = 0 }, new() { IdleTime = 100, KernelTime = 200, UserTime = 800 }];

        ProcessorTimesReader.BusyPercents(before, after).Should().Equal(10, 90);
        ProcessorTimesReader.BusyPercents(before, [after[0]]).Should().BeEmpty("a changed processor count gives no figure");
    }

    [Fact]
    public void Read_ThisPc_OneEntryPerLogicalProcessorOfTheGroup()
    {
        var cores = new ProcessorTimesReader().Read();

        cores.Should().NotBeEmpty();
        cores.Length.Should().BeLessThanOrEqualTo(Environment.ProcessorCount);
        cores.Should().OnlyContain(c => c.KernelTime >= c.IdleTime, "kernel time includes idle time (G2)");
    }

    [Fact]
    public void ProcessorPerformance_Size_Is48Bytes()
    {
        System.Runtime.InteropServices.Marshal.SizeOf<HostMetricsNativeMethods.ProcessorPerformance>().Should().Be(48);
    }
}
