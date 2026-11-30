using NetworkTester.Domain.Samples;
using NetworkTester.Engine.HostMetrics;
using NetworkTester.Engine.Runs;

namespace NetworkTester.Engine.Runners.UdpEcho;

/// <summary>
/// Passes the echo runner's samples on and adds each finalised batch's probe bytes to the <see cref="TestTrafficMeter"/>
/// (PRP 10, gap C-G8): sent = every probe's size, received = the size of every echo that came back, each with its
/// estimated header bytes (<see cref="WireOverhead"/>, PRP 13 G6). At most one batch
/// a second, so the meter sees a second's totals, never a packet.
/// </summary>
internal sealed class TrafficCountingProgress(IProgress<RunSample> inner, TestTrafficMeter traffic) : IProgress<RunSample>
{
    public void Report(RunSample value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value is RunSample.EchoBatch batch)
        {
            long sent = 0;
            long received = 0;
            long echoes = 0;
            foreach (var probe in batch.Samples)
            {
                sent += probe.PayloadBytes;
                if (probe.Status is EchoStatus.Received or EchoStatus.Late)
                {
                    received += probe.PayloadBytes;
                    echoes++;
                }
            }

            // PRP 13 G6: with the header bytes the card counts too.
            traffic.AddOut(WireOverhead.Udp(sent, batch.Samples.Length));
            traffic.AddIn(WireOverhead.Udp(received, echoes));
        }

        inner.Report(value);
    }
}
