using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Statistics;

namespace NetworkTester.Storage.Tests.Support;

internal static class TestRollups
{
    /// <summary>A minute row whose histogram holds <paramref name="rttUs"/>; one probe more was sent than received.</summary>
    public static MinuteRollup Minute(DeviceId peer, DateTimeOffset minuteUtc, params long[] rttUs)
    {
        var histogram = new LogHistogram();
        foreach (var value in rttUs)
        {
            histogram.Record(value);
        }

        return new MinuteRollup(peer, minuteUtc, rttUs.Length + 1, rttUs.Length, 1, 0, rttUs.Length == 0 ? null : rttUs.Min(),
            histogram.ToBytes(), 500, 40, UnderLoad: false, Label: null, IsHourly: false);
    }
}
