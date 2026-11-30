using System.Net;
using System.Security.Cryptography;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Monitoring;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Tests.Support.Timing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Probes;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Monitoring;

/// <summary>The responder side of a monitoring segment (PRP 14 G3): per-minute received sets instead of per-second counts.</summary>
public sealed class MonitoringResponderTests
{
    private const long Ms = 1_000_000;

    [Fact]
    public void UdpEchoResponder_MonitoringSegment_SendsPerMinuteChunksNotProgress()
    {
        var clock = new FakeClock();
        var spec = MonitoringSegmentPlanner.SpecFor(10, TestTimes.Start, TestTimes.Start.AddMinutes(5), firstSegment: false);
        var state = new EchoResponderState(Arm(clock, spec), spec, clock);
        state.IsMonitoring.Should().BeTrue();
        state.Start(clock.NowNs(), spec);

        // Minute 0: 600 probes, three never arrive; then 45 more while the chunk is not due yet.
        for (var i = 0; i < 645; i++)
        {
            if (i is not (3 or 4 or 5))
            {
                state.TryAdmit((uint)(1_000 + i), clock.NowNs()).Should().BeTrue();
            }

            clock.AdvanceNs(100 * Ms);
            state.Tick(clock.NowNs());
            if (i == 640)
            {
                state.Chunks.TryRead(out _).Should().BeFalse("chunk 0 is due 60 s + 3 s + 1.5 s after Start, not at 64.1 s");
            }
        }

        state.Chunks.TryRead(out var chunk).Should().BeTrue();
        chunk!.Chunk.Should().Be(0);
        chunk.Last.Should().BeFalse();
        chunk.Responder.FirstSeq.Should().Be(1_000u);
        chunk.Responder.Received.Should().Be(642);
        chunk.Responder.ReceiveTimesNs.Should().BeEmpty("only the set travels; receive times are in each echo");
        ResultEncoding.IsReceived(chunk.Responder.ReceivedBitmap, 2).Should().BeTrue();
        ResultEncoding.IsReceived(chunk.Responder.ReceivedBitmap, 3).Should().BeFalse("never reached this side");
        ResultEncoding.IsReceived(chunk.Responder.ReceivedBitmap, 644).Should().BeTrue();
        state.Progress.TryRead(out _).Should().BeFalse("a monitoring segment sends no per-second Progress");

        state.TryAdmit(1_645, clock.NowNs());
        var remainder = state.BuildMonitoringRemainder();
        remainder.FirstSeq.Should().Be(1_645u, "the final report starts where the last chunk ended");
        remainder.Received.Should().Be(1);
        remainder.ReceiveTimesNs.Should().BeEmpty();
    }

    private static ArmedSession Arm(FakeClock clock, Domain.Specs.UdpEchoSpec spec)
    {
        var table = new SessionTable(clock.Time, new FixedOptionsMonitor<EngineOptions>(new EngineOptions()));
        var request = new ArmedSessionRequest(
            RunId.New(), DeviceId.New(), "HQ", ProfileKind.Monitoring, spec, IPAddress.Loopback, IsHeavy: false, TestTimes.Start.AddHours(1));
        return table.Create(request, SessionToken.NewRandom(), RandomNumberGenerator.GetBytes(ProbeMac.KeyLength));
    }
}
