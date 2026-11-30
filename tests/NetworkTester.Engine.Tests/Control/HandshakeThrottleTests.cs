using System.Net;
using Microsoft.Extensions.Time.Testing;
using NetworkTester.Domain;
using NetworkTester.Engine.Control;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Control;

public sealed class HandshakeThrottleTests
{
    private static readonly IPAddress s_branch = IPAddress.Parse("10.20.0.5");

    private readonly FakeTimeProvider _time = TestTimes.NewFakeTime();

    [Fact]
    public void TryBeginHandshake_PerSourceLimit_RefusesThatSourceOnly()
    {
        var throttle = new HandshakeThrottle(_time);
        for (var i = 0; i < NetworkTesterDefaults.MaxPendingHandshakesPerSource; i++)
        {
            throttle.TryBeginHandshake(s_branch).Should().BeTrue();
        }

        throttle.TryBeginHandshake(s_branch).Should().BeFalse("a failure only counts after its 5 s timeout, so in-progress handshakes are capped");
        throttle.TryBeginHandshake(IPAddress.Parse("203.0.113.7")).Should().BeTrue();

        throttle.EndHandshake(s_branch);
        throttle.TryBeginHandshake(s_branch).Should().BeTrue();
    }

    [Fact]
    public void TryBeginHandshake_GlobalLimit_RefusesEverySource()
    {
        var throttle = new HandshakeThrottle(_time);
        for (var i = 0; i < NetworkTesterDefaults.MaxPendingHandshakes; i++)
        {
            throttle.TryBeginHandshake(Source(i)).Should().BeTrue();
        }

        throttle.TryBeginHandshake(s_branch).Should().BeFalse();

        throttle.EndHandshake(Source(0));
        throttle.TryBeginHandshake(s_branch).Should().BeTrue();
    }

    [Fact]
    public void EndHandshake_WithoutBegin_IsIgnored()
    {
        var throttle = new HandshakeThrottle(_time);

        throttle.EndHandshake(s_branch);

        throttle.TryBeginHandshake(s_branch).Should().BeTrue();
    }

    [Fact]
    public void RecordFailure_ManySourcesLongAgo_PrunesTheStaleOnes()
    {
        var throttle = new HandshakeThrottle(_time);
        for (var i = 0; i <= HandshakeThrottle.PruneAbove; i++)
        {
            throttle.RecordFailure(Source(i));
        }

        _time.Advance(TimeSpan.FromMinutes(2));
        throttle.RecordFailure(s_branch);

        throttle.TrackedSources.Should().Be(1, "only the source that failed within the last minute is kept");
    }

    [Fact]
    public void IsBlocked_FiveFailuresInAMinute_BlocksUntilTheyAge()
    {
        var throttle = new HandshakeThrottle(_time);
        for (var i = 0; i < NetworkTesterDefaults.HandshakeFailuresPerMinute; i++)
        {
            throttle.RecordFailure(s_branch);
        }

        throttle.IsBlocked(s_branch).Should().BeTrue();
        _time.Advance(TimeSpan.FromMinutes(1));
        throttle.IsBlocked(s_branch).Should().BeFalse();
    }

    private static IPAddress Source(int i) => new([198, 51, (byte)(i / 256), (byte)(i % 256)]);
}
