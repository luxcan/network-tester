using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runners.PathMtu;

namespace NetworkTester.Engine.Tests.Runners.PathMtu;

/// <summary>The passive side's end rule: silence after blackholed sizes is never taken for the end of the search.</summary>
public sealed class MtuSearchMirrorTests
{
    private const long Ms = 1_000_000;
    private static readonly PathMtuSpec s_spec = PathMtuSpec.Default(TestDirection.InitiatorToResponder, IpVersion.IPv4, idleRtt: null);

    [Theory]
    [InlineData(1372)]
    [InlineData(1200)]
    [InlineData(600)]
    [InlineData(1471)]
    public void QuietWindow_BlackholeAboveCap_CoversEverythingTheActiveSideStillSends(int cap)
    {
        // The active side's timeline: an acknowledged try costs the 50 ms spacing, a lost one the 300 ms time-out.
        var mirror = new MtuSearchMirror(s_spec, fragmentCheck: true);
        var active = new MtuSearch(s_spec.FloorBytes, s_spec.CeilingBytes);
        var now = 0L;
        var arrivals = new List<(long Ns, long Window)>();
        while (active.NextSize is { } size)
        {
            if (size <= cap)
            {
                mirror.OnArrival(size, noDf: false);
                arrivals.Add((now, mirror.QuietWindowNs));
                now += 50 * Ms;
                active.Report(size, MtuTryOutcome.Acked);
            }
            else
            {
                now += 3 * 300 * Ms;
                active.Report(size, MtuTryOutcome.TimedOut);
            }
        }

        var end = now + (3 * 300 * Ms);   // the lost non-DF fragment check
        mirror.Diverged.Should().BeFalse();
        arrivals.Should().NotBeEmpty();
        var (lastNs, window) = arrivals[^1];
        (lastNs + window).Should().BeGreaterThan(end, "the passive side keeps answering until the active side is done");
        arrivals.Zip(arrivals.Skip(1), (a, b) => b.Ns - a.Ns <= a.Window).Should().OnlyContain(fits => fits,
            "no silence between two arrivals is longer than the window the first one opened");
    }

    [Fact]
    public void QuietWindow_HealthyPath_ShortOnceTheFloorArrived()
    {
        var mirror = new MtuSearchMirror(s_spec, fragmentCheck: true);

        mirror.OnArrival(s_spec.CeilingBytes, noDf: false);
        mirror.OnArrival(s_spec.FloorBytes, noDf: false);

        mirror.QuietWindowNs.Should().BeLessThan(2_100 * Ms, "nothing is left but a retry of the floor: one size, then 1 s");
    }

    [Fact]
    public void OnArrival_SizeTheSearchCannotReach_Diverged()
    {
        var mirror = new MtuSearchMirror(s_spec, fragmentCheck: false);
        mirror.OnArrival(s_spec.CeilingBytes, noDf: false);
        mirror.OnArrival(s_spec.FloorBytes, noDf: false);

        mirror.OnArrival(1_000, noDf: false);

        mirror.Diverged.Should().BeTrue("the search was over: only lost acks can explain a new size");
        mirror.QuietWindowNs.Should().Be(long.MaxValue, "the caller falls back to the session's budget");
    }
}
