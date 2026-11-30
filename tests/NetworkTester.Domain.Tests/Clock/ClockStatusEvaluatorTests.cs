using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Clock;
using NetworkTester.Domain.Devices;

namespace NetworkTester.Domain.Tests.Clock;

public class ClockStatusEvaluatorTests
{
    private const string Server = "time.example.lan";
    private static readonly DateTimeOffset s_now = new(2026, 3, 2, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public void Evaluate_WindowsNotSyncing_LocalCmos_IsRedOutOfSync()
    {
        var status = ClockStatusEvaluator.Evaluate(Inputs() with { Windows = new WindowsTimeStatus(true, null, null, false, null) });

        status.Kind.Should().Be(ClockStatusKind.OutOfSync);
        status.Level.Should().Be(Level.Red);
        status.Reason.Should().Be("Windows has no time source for this clock.");
    }

    [Fact]
    public void Evaluate_LastSyncOlderThanTwoHours_IsRed()
    {
        var status = ClockStatusEvaluator.Evaluate(Inputs() with { Windows = Synced(s_now - TimeSpan.FromMinutes(121)) });

        status.Kind.Should().Be(ClockStatusKind.OutOfSync);
        status.Reason.Should().Be("Windows last synced the clock 2 h ago.");
    }

    [Fact]
    public void Evaluate_LastSyncThreeDaysAgo_ReasonSaysDays()
    {
        ClockStatusEvaluator.Evaluate(Inputs() with { Windows = Synced(s_now - TimeSpan.FromDays(3)) }).Reason
            .Should().Be("Windows last synced the clock 3 days ago.");
    }

    [Fact]
    public void Evaluate_NeverSynced_ReasonSaysSinceItStarted()
    {
        ClockStatusEvaluator.Evaluate(Inputs() with { Windows = new WindowsTimeStatus(true, Server, null, true, null) }).Reason
            .Should().Be("Windows has not synced the clock since it started.");
    }

    [Fact]
    public void Evaluate_LastSyncExactlyTwoHours_IsGreen()
    {
        ClockStatusEvaluator.Evaluate(Inputs() with { Windows = Synced(s_now - TimeSpan.FromHours(2)) }).Kind.Should().Be(ClockStatusKind.Synced);
    }

    [Fact]
    public void Evaluate_SntpUnreachable_WindowsSynced_IsAmberUnverified()
    {
        var status = ClockStatusEvaluator.Evaluate(Inputs() with { OwnCheck = null, OwnCheckFailure = "Could not reach time.example.lan (UDP 123)." });

        status.Kind.Should().Be(ClockStatusKind.Unverified);
        status.Level.Should().Be(Level.Amber);
        status.Reason.Should().Be("Windows says the clock is synced, but the app could not reach time.example.lan to check.");
    }

    [Fact]
    public void Evaluate_SntpStaleOver30Minutes_TreatedAsUnreachable()
    {
        var stale = Own(0.3, 0.5) with { AtUtc = s_now - TimeSpan.FromMinutes(31) };

        ClockStatusEvaluator.Evaluate(Inputs() with { OwnCheck = stale }).Kind.Should().Be(ClockStatusKind.Unverified);
    }

    [Fact]
    public void Evaluate_OwnOffsetAbove10ms_IsRed()
    {
        var status = ClockStatusEvaluator.Evaluate(Inputs() with { OwnCheck = Own(-10.1, 0.5) });

        status.Kind.Should().Be(ClockStatusKind.OutOfSync);
        status.Reason.Should().Be("This clock is off by 10.1 ms against time.example.lan.");
    }

    [Fact]
    public void Evaluate_OwnOffsetExactly10ms_IsGreen()
    {
        ClockStatusEvaluator.Evaluate(Inputs() with { OwnCheck = Own(10.0, 0.5) }).Kind.Should().Be(ClockStatusKind.Synced);
    }

    [Fact]
    public void Evaluate_AllGood_IsGreenWithOwnBound()
    {
        var status = ClockStatusEvaluator.Evaluate(Inputs());

        status.Kind.Should().Be(ClockStatusKind.Synced);
        status.Reason.Should().BeNull();
        status.DisplayText.Should().Be("Synced ±0.5 ms");
        status.ShortText.Should().Be("±0.5 ms");
        status.StripText.Should().Be("Clock: synced ±0.5 ms");
    }

    [Fact]
    public void Evaluate_WindowsUnknown_SntpGood_IsAmberNeverGreen()
    {
        var status = ClockStatusEvaluator.Evaluate(Inputs() with { Windows = WindowsTimeStatus.Unknown });

        status.Kind.Should().Be(ClockStatusKind.Unverified);
        status.Reason.Should().Be("Windows' own sync status could not be read.");
    }

    [Fact]
    public void Evaluate_WindowsUnknown_NoCheck_IsUnknown()
    {
        var status = ClockStatusEvaluator.Evaluate(Inputs() with { Windows = WindowsTimeStatus.Unknown, OwnCheck = null });

        status.Kind.Should().Be(ClockStatusKind.Unknown);
        status.Reason.Should().Be("Not checked yet.");
    }

    [Fact]
    public void Evaluate_UnresolvedTimeStep_IsRedEvenWhenAllElseGood()
    {
        var step = new TimeStep(new DateTimeOffset(2026, 3, 2, 9, 14, 0, TimeSpan.Zero), 1_000, 2_000);

        var status = ClockStatusEvaluator.Evaluate(Inputs() with { UnresolvedStep = step });

        status.Kind.Should().Be(ClockStatusKind.OutOfSync);
        status.Reason.Should().Be("The clock stepped by 2.0 s at 09:14.");
    }

    [Fact]
    public void Evaluate_BackwardStepUnderOneSecond_NamesMilliseconds()
    {
        var step = new TimeStep(new DateTimeOffset(2026, 3, 2, 9, 14, 0, TimeSpan.Zero), 1_000, -250);

        ClockStatusEvaluator.Evaluate(Inputs() with { UnresolvedStep = step }).Reason.Should().Be("The clock stepped by 250 ms at 09:14.");
    }

    [Fact]
    public void CrossCheck_OffsetsAgreeWithinBounds_ConsistentText()
    {
        // Local +0.3 ms, peers -0.2 / +0.1 ms against the server: expected peer − local = 0.5 / 0.2 ms.
        var outcome = ClockStatusEvaluator.CrossCheck("HQ", Own(0.3, 0.5), [Evidence("Branch-02", 0.4, -0.2), Evidence("DR-Site", -0.1, 0.1)], s_now);

        outcome.Text.Should().Be("Consistent with 2 of 2 reachable devices");
        outcome.Consistent.Should().Be(2);
        outcome.Compared.Should().Be(2);
        outcome.WrongDeviceName.Should().BeNull();
        outcome.BlamedPeers.Should().BeEmpty();
    }

    [Fact]
    public void CrossCheck_PeerDisagreesBeyondBounds_RedNamingThePeer()
    {
        var outcome = ClockStatusEvaluator.CrossCheck("HQ", Own(0.3, 0.5), [Evidence("Branch-02", 40.5, -0.2), Evidence("DR-Site", -0.1, 0.1)], s_now);

        var peer = ClockStatusEvaluator.ForPeer(new ClockStatus(ClockStatusKind.Synced, 0.4, null), Id("Branch-02"), outcome);
        peer.Kind.Should().Be(ClockStatusKind.OutOfSync);
        peer.Reason.Should().Be("Clock at Branch-02 is wrong by about 40 ms");
        ClockStatusEvaluator.ForPeer(new ClockStatus(ClockStatusKind.Synced, 0.4, null), Id("DR-Site"), outcome).Kind.Should().Be(ClockStatusKind.Synced);
        ClockStatusEvaluator.Evaluate(Inputs() with { CrossCheck = outcome }).Kind.Should().Be(ClockStatusKind.Synced, "the local clock agrees with DR-Site");
        outcome.Text.Should().Be("Consistent with 1 of 2 reachable devices");
    }

    [Fact]
    public void CrossCheck_LocalDisagreesWithAllPeers_RedNamingThisDevice()
    {
        var outcome = ClockStatusEvaluator.CrossCheck("HQ", Own(0.3, 0.5), [Evidence("Branch-02", 40.5, -0.2), Evidence("DR-Site", 40.2, 0.1)], s_now);

        outcome.WrongDeviceName.Should().Be("HQ");
        outcome.Text.Should().Be("Clock at HQ is wrong by about 40 ms");
        var local = ClockStatusEvaluator.Evaluate(Inputs() with { CrossCheck = outcome });
        local.Kind.Should().Be(ClockStatusKind.OutOfSync);
        local.Reason.Should().Be("Clock at HQ is wrong by about 40 ms");
    }

    [Fact]
    public void CrossCheck_OnePeerBothGreen_Disagree_RedOnBoth()
    {
        var outcome = ClockStatusEvaluator.CrossCheck("HQ", Own(0.3, 0.5), [Evidence("Branch-02", 40.5, -0.2)], s_now);

        outcome.Text.Should().Be("Clocks at HQ and Branch-02 disagree by about 40 ms");
        ClockStatusEvaluator.Evaluate(Inputs() with { CrossCheck = outcome }).Kind.Should().Be(ClockStatusKind.OutOfSync);
        var peer = ClockStatusEvaluator.ForPeer(new ClockStatus(ClockStatusKind.Synced, 0.4, null), Id("Branch-02"), outcome);
        peer.Kind.Should().Be(ClockStatusKind.OutOfSync);
        peer.Reason.Should().Be("Clocks at HQ and Branch-02 disagree by about 40 ms");
    }

    [Fact]
    public void CrossCheck_EvidenceOlderThanOneHour_Ignored()
    {
        var old = Evidence("Branch-02", 40.5, -0.2) with { AtUtc = s_now - TimeSpan.FromMinutes(61) };

        var outcome = ClockStatusEvaluator.CrossCheck("HQ", Own(0.3, 0.5), [old], s_now);

        outcome.Text.Should().Be("No reachable devices to compare with yet");
        outcome.Compared.Should().Be(0);
    }

    [Fact]
    public void CrossCheck_PeerOwnCheckStale_NotCompared()
    {
        var evidence = Evidence("Branch-02", 40.5, -0.2);
        evidence = evidence with { PeerOwnCheck = evidence.PeerOwnCheck! with { AtUtc = s_now - TimeSpan.FromMinutes(45) } };

        ClockStatusEvaluator.CrossCheck("HQ", Own(0.3, 0.5), [evidence], s_now).Compared.Should().Be(0);
    }

    [Fact]
    public void CrossCheck_TwoPeersShareAName_OnlyTheInconsistentOneIsBlamed()
    {
        var wrong = Evidence("Branch-02", 40.5, -0.2);
        var right = Evidence("Branch-02", -0.1, 0.1) with { PeerId = Id("DR-Site") };

        var outcome = ClockStatusEvaluator.CrossCheck("HQ", Own(0.3, 0.5), [wrong, right], s_now);

        var reported = new ClockStatus(ClockStatusKind.Synced, 0.4, null);
        ClockStatusEvaluator.ForPeer(reported, wrong.PeerId, outcome).Kind.Should().Be(ClockStatusKind.OutOfSync);
        ClockStatusEvaluator.ForPeer(reported, right.PeerId, outcome).Should().Be(reported, "blame is by device id, not by name");
    }

    [Fact]
    public void CrossCheck_PeerOwnCheckStampedTwoHoursAhead_NotCompared()
    {
        var evidence = Evidence("Branch-02", 40.5, -0.2);
        evidence = evidence with { PeerOwnCheck = evidence.PeerOwnCheck! with { AtUtc = s_now + TimeSpan.FromHours(2) } };

        ClockStatusEvaluator.CrossCheck("HQ", Own(0.3, 0.5), [evidence], s_now).Compared.Should().Be(0);
    }

    [Theory]
    [InlineData(-31, false)]
    [InlineData(-30, true)]
    [InlineData(0, true)]
    [InlineData(30, true)]
    [InlineData(31, false)]
    public void SntpMeasurement_IsFreshAt_BoundedOnBothSides(int minutesSinceCheck, bool fresh)
    {
        var check = new SntpMeasurement(Server, 0.3, 0.5, s_now);

        check.IsFreshAt(s_now + TimeSpan.FromMinutes(minutesSinceCheck)).Should().Be(fresh);
    }

    private static ClockInputs Inputs() =>
        new(Synced(s_now - TimeSpan.FromMinutes(6)), Own(0.3, 0.5), null, null, null, "HQ", Server, s_now);

    private static WindowsTimeStatus Synced(DateTimeOffset lastSync) => new(true, Server, lastSync, true, null);

    private static SntpMeasurement Own(double offsetMs, double boundMs) => new(Server, offsetMs, boundMs, s_now - TimeSpan.FromMinutes(1));

    /// <summary>The peer measured at <paramref name="estimateMs"/> (peer − HQ, ± 0.2 ms) with its own check at <paramref name="peerOwnMs"/> ± 0.4 ms.</summary>
    private static PeerClockEvidence Evidence(string peer, double estimateMs, double peerOwnMs) =>
        new(Id(peer), peer, new PeerOffsetEstimate(estimateMs, 0.2, 0, 50), new SntpMeasurement(peer, peerOwnMs, 0.4, s_now - TimeSpan.FromMinutes(2)), s_now - TimeSpan.FromMinutes(5));

    private static DeviceId Id(string peer) => peer switch
    {
        "Branch-02" => new(Guid.Parse("FFFFFFFF-0000-0000-0000-000000000002")),
        "DR-Site" => new(Guid.Parse("FFFFFFFF-0000-0000-0000-000000000003")),
        _ => throw new ArgumentOutOfRangeException(nameof(peer), peer, null),
    };
}
