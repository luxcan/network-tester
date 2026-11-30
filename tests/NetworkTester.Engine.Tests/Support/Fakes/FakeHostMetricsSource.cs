using System.Collections.Concurrent;
using System.Net;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>
/// A quiet wired PC on a 1 Gbit/s card (PRP 13): every sample is <see cref="Next"/> with the time of the fake or real
/// <see cref="TimeProvider"/> and "other traffic" = <see cref="CardBytesPerSecond"/> − the test bytes given since the
/// previous call (floored at 0, as the real source does). A test changes <see cref="Next"/> to script a series.
/// </summary>
internal sealed class FakeHostMetricsSource(TimeProvider time) : IHostMetricsSource
{
    private readonly Lock _lock = new();
    private long? _lastTestBytes;

    public static NicFacts Ethernet { get; } = new("7", "Ethernet", 1_000_000_000, true, ConnectionKind.Wired, false, null);

    public NicFacts Route { get; set; } = Ethernet;

    public HostMetricsSample Next { get; set; } = new(
        0, 12, 30, 1.5, "Ethernet", 1_000_000_000, true, 0, 0, 0, 0, 0, 0, 0, ConnectionKind.Wired, null, false, string.Empty);

    /// <summary>What the card moved each second, in and out together (bit/s).</summary>
    public long CardBytesPerSecond { get; set; }

    public bool Locked { get; set; }

    public ConcurrentQueue<IPAddress> Described { get; } = new();

    public int Samples { get; private set; }

    /// <summary>Runs inside <see cref="DescribeRouteTo"/>, e.g. to move a fake clock on as a slow WMI read would.</summary>
    public Action? OnDescribe { get; set; }

    public NicFacts DescribeRouteTo(IPAddress peer)
    {
        Described.Enqueue(peer);
        OnDescribe?.Invoke();
        return Route;
    }

    public HostMetricsSample Sample(NicFacts nic, long testBytesIn, long testBytesOut)
    {
        lock (_lock)
        {
            Samples++;
            var test = testBytesIn + testBytesOut;
            var delta = _lastTestBytes is { } last ? test - last : 0;
            _lastTestBytes = test;
            return Next with
            {
                UtcTicks = time.GetUtcNow().UtcTicks,
                NicName = nic.Name,
                OtherTrafficBps = Math.Max(0, (CardBytesPerSecond - delta) * 8),
            };
        }
    }

    public bool IsSessionLocked() => Locked;
}
