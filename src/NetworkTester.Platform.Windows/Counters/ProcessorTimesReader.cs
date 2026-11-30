using NetworkTester.Platform.Windows.Interop;

namespace NetworkTester.Platform.Windows.Counters;

/// <summary>
/// Per logical processor idle / kernel / user times from <c>NtQuerySystemInformation(SystemProcessorPerformanceInformation)</c>
/// (PRP 13 G1: no localised counter names, no package, no admin). Only the caller's processor group is returned (G3).
/// </summary>
internal sealed class ProcessorTimesReader
{
    private const double PercentPerUnit = 100;
    private static readonly int s_entryBytes = System.Runtime.CompilerServices.Unsafe.SizeOf<HostMetricsNativeMethods.ProcessorPerformance>();

    private HostMetricsNativeMethods.ProcessorPerformance[] _buffer = new HostMetricsNativeMethods.ProcessorPerformance[Environment.ProcessorCount];

    /// <summary>
    /// Busy % of one core over a delta (G2): KernelTime already includes IdleTime, so busy = (Δkernel + Δuser − Δidle) /
    /// (Δkernel + Δuser), clamped to 0–100; 0 when no time passed.
    /// </summary>
    public static double BusyPercent(long deltaIdle, long deltaKernel, long deltaUser)
    {
        var total = deltaKernel + deltaUser;
        if (total <= 0)
        {
            return 0;
        }

        return Math.Clamp((total - deltaIdle) * PercentPerUnit / total, 0, PercentPerUnit);
    }

    /// <summary>Busy % of each processor between two reads of the same length; empty when the lengths differ.</summary>
    public static double[] BusyPercents(
        IReadOnlyList<HostMetricsNativeMethods.ProcessorPerformance> previous, IReadOnlyList<HostMetricsNativeMethods.ProcessorPerformance> current)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(current);
        if (previous.Count != current.Count)
        {
            return [];
        }

        var busy = new double[current.Count];
        for (var i = 0; i < busy.Length; i++)
        {
            busy[i] = BusyPercent(
                current[i].IdleTime - previous[i].IdleTime, current[i].KernelTime - previous[i].KernelTime, current[i].UserTime - previous[i].UserTime);
        }

        return busy;
    }

    /// <summary>One read of every processor of this group; throws <see cref="InvalidOperationException"/> on an NTSTATUS failure.</summary>
    public unsafe HostMetricsNativeMethods.ProcessorPerformance[] Read()
    {
        while (true)
        {
            int status;
            uint returned;
            fixed (HostMetricsNativeMethods.ProcessorPerformance* buffer = _buffer)
            {
                status = HostMetricsNativeMethods.NtQuerySystemInformation(
                    HostMetricsNativeMethods.SystemProcessorPerformanceInformation, buffer, (uint)(_buffer.Length * s_entryBytes), out returned);
            }

            if (status == HostMetricsNativeMethods.StatusInfoLengthMismatch && returned > _buffer.Length * s_entryBytes)
            {
                _buffer = new HostMetricsNativeMethods.ProcessorPerformance[(returned + s_entryBytes - 1) / s_entryBytes];
                continue;
            }

            if (status != HostMetricsNativeMethods.StatusSuccess)
            {
                throw new InvalidOperationException($"NtQuerySystemInformation failed with 0x{status:X8}.");
            }

            var count = (int)(returned / s_entryBytes);
            return _buffer.AsSpan(0, Math.Min(count, _buffer.Length)).ToArray();
        }
    }
}
