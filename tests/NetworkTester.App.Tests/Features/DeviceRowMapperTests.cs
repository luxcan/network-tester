using NetworkTester.App.Features.Devices;
using NetworkTester.App.Tests.Support;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Clock;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Sessions;

namespace NetworkTester.App.Tests.Features;

/// <summary>PRP 17 § 5 cell mapping tables, word for word (Main.dc.html rows 1–4), in a fixed UTC zone.</summary>
public sealed class DeviceRowMapperTests
{
    private static readonly DateTimeOffset s_now = new(2026, 11, 28, 9, 30, 0, TimeSpan.Zero);
    private static readonly TimeZoneInfo s_zone = TimeZoneInfo.Utc;

    public static TheoryData<string, string, string?> AddressCases() => new()
    {
        { "changed", "branch02.example.lan", "address changed 09:14 (was 10.1.2.3)" },
        { "nat", "10.30.0.8", "via NAT · tests run from HQ" },
        { "peerOnly", "10.30.0.8", "tests run from Branch-02 only" },
        { "resolved", "branch02.example.lan", "10.20.0.5" },
        { "plain", "10.40.0.3", null },
    };

    public static TheoryData<Reachability, bool, bool, string, string?, bool> ReachableCases() => new()
    {
        { Reachability.Up, true, false, "Up · 4 s ago", null, false },
        { Reachability.Degraded, true, false, "Degraded · 1 min", null, false },
        { Reachability.Unreachable, true, false, "Unreachable · 2 min", null, true },
        { Reachability.NotRunning, true, true, "Not running", "app closed since 08:40", false },
        { Reachability.Unknown, true, true, "Not heard yet", null, false },
        { Reachability.Revoked, false, false, "Revoked", "12 Nov", false },
    };

    [Theory]
    [MemberData(nameof(AddressCases))]
    public void Address_EachCase_MatchesMockup(string kind, string primary, string? secondary)
    {
        var peer = kind switch
        {
            "changed" => Peer("branch02.example.lan") with
            {
                AddressChangedUtc = s_now.AddMinutes(-16),
                PreviousAddress = "10.1.2.3",
                LastResolvedAddress = "10.20.0.5",
            },
            "nat" => Peer("10.30.0.8") with { ViaNat = true, DialDirections = DialDirections.ThisToPeer },
            "peerOnly" => Peer("10.30.0.8") with { DialDirections = DialDirections.PeerToThis },
            "resolved" => Peer("branch02.example.lan") with { LastResolvedAddress = "10.20.0.5" },
            _ => Peer("10.40.0.3") with { LastResolvedAddress = "10.40.0.3" },
        };

        var cell = DeviceRowMapper.Address(peer, "HQ", s_now, s_zone);

        cell.Should().Be(new AddressCell(primary, secondary));
    }

    [Fact]
    public void Address_ChangedMoreThan24hAgo_ShowsResolvedIpInstead()
    {
        var peer = Peer("branch02.example.lan") with
        {
            AddressChangedUtc = s_now.AddHours(-25),
            PreviousAddress = "10.1.2.3",
            LastResolvedAddress = "10.20.0.5",
        };

        DeviceRowMapper.Address(peer, "HQ", s_now, s_zone).Should().Be(new AddressCell("branch02.example.lan", "10.20.0.5"));
    }

    [Fact]
    public void Address_ChangedYesterdayWithin24h_NamesTheDay()
    {
        var peer = Peer("branch02.example.lan") with { AddressChangedUtc = s_now.AddHours(-20), PreviousAddress = null };

        DeviceRowMapper.Address(peer, "HQ", s_now, s_zone).Secondary.Should().Be("address changed yesterday 13:30");
    }

    [Theory]
    [InlineData("0.9.2", true, "older than HQ")]
    [InlineData("1.0.0", false, null)]
    [InlineData("1.1.0", false, null)]
    [InlineData("0.10.0", true, "older than HQ")]
    [InlineData("abc", false, null)]
    public void Version_OlderNewerEqualUnparseable(string peerVersion, bool older, string? note)
    {
        var cell = DeviceRowMapper.Version(peerVersion, new Version(1, 0, 0), "HQ");

        cell.Should().Be(new VersionCell(peerVersion, note, older));
    }

    [Fact]
    public void Version_LocalUnknown_NeverOlder()
    {
        DeviceRowMapper.Version("0.9.2", null, "HQ").IsOlder.Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(ReachableCases))]
    public void Reachable_EachState_MatchesU9(Reachability reachability, bool hasDot, bool hollow, string text, string? note, bool strong)
    {
        var heard = reachability switch
        {
            Reachability.Up => s_now.AddSeconds(-4),
            Reachability.Degraded => s_now.AddSeconds(-60),
            Reachability.Unreachable => s_now.AddSeconds(-150),
            Reachability.NotRunning => new DateTimeOffset(2026, 11, 28, 8, 40, 0, TimeSpan.Zero),
            _ => (DateTimeOffset?)null,
        };
        var status = Status(reachability) with { LastHeardUtc = heard };
        var revoked = reachability == Reachability.Revoked ? new DateTimeOffset(2026, 11, 12, 14, 0, 0, TimeSpan.Zero) : (DateTimeOffset?)null;

        var cell = DeviceRowMapper.Reachable(status, revoked, s_now, s_zone);

        cell.Should().Be(new ReachableCell(reachability, hasDot, hollow, text, note, strong));
    }

    [Fact]
    public void Reachable_NotRunningSinceYesterday_ShowsDate()
    {
        var status = Status(Reachability.NotRunning) with { LastHeardUtc = new DateTimeOffset(2026, 11, 27, 17, 40, 0, TimeSpan.Zero) };

        DeviceRowMapper.Reachable(status, null, s_now, s_zone).Note.Should().Be("app closed since 27 Nov");
    }

    [Fact]
    public void Reachable_UsesTheViewersZone()
    {
        var plusTwo = TimeZoneInfo.CreateCustomTimeZone("UTC+2", TimeSpan.FromHours(2), "UTC+2", "UTC+2");
        var status = Status(Reachability.NotRunning) with { LastHeardUtc = new DateTimeOffset(2026, 11, 28, 6, 40, 0, TimeSpan.Zero) };

        DeviceRowMapper.Reachable(status, null, s_now, plusTwo).Note.Should().Be("app closed since 08:40");
    }

    [Fact]
    public void Live_Fresh_FormatsValues()
    {
        var cells = DeviceRowMapper.Live(Status(Reachability.Up) with { Live = Live(12.4, 0, 0.9) }, s_now);

        cells.Rtt.Should().Be("12.4 ms");
        cells.Loss.Should().Be("0.00 %");
        cells.Jitter.Should().Be("0.9 ms");
        cells.LossLevel.Should().BeNull();
        cells.IsDisabled.Should().BeFalse();
        cells.AgeText.Should().BeNull();
    }

    [Fact]
    public void Live_Stale_GreyAndNeverColoured()
    {
        var live = Live(12.4, 2, 0.9) with { IsStale = true, AsOfUtc = s_now.AddMinutes(-3) };

        var cells = DeviceRowMapper.Live(Status(Reachability.Up) with { Live = live }, s_now);

        cells.IsStale.Should().BeTrue();
        cells.IsDisabled.Should().BeTrue();
        cells.LossLevel.Should().BeNull("a stale value is never coloured");
        cells.AgeText.Should().Be("3 min ago");
        cells.Rtt.Should().Be("12.4 ms");
    }

    [Theory]
    [InlineData(Reachability.NotRunning)]
    [InlineData(Reachability.Unreachable)]
    [InlineData(Reachability.Unknown)]
    [InlineData(Reachability.Revoked)]
    public void Live_NotUp_ShowsDashes(Reachability reachability)
    {
        var cells = DeviceRowMapper.Live(Status(reachability) with { Live = Live(12.4, 0, 0.9) }, s_now);

        new[] { cells.Rtt, cells.Loss, cells.Jitter }.Should().Equal("—", "—", "—");
        cells.IsDisabled.Should().BeTrue();
        cells.LossLevel.Should().BeNull();
    }

    [Fact]
    public void Live_NothingSentOrNoSummary_ShowsDashesNeverZero()
    {
        DeviceRowMapper.Live(Status(Reachability.Up) with { Live = Live(null, null, null) with { Sent = 0 } }, s_now).Loss.Should().Be("—");
        DeviceRowMapper.Live(Status(Reachability.Up), s_now).Loss.Should().Be("—");
    }

    [Theory]
    [InlineData(0.0, null)]
    [InlineData(0.42, Level.Amber)]
    [InlineData(1.0, Level.Red)]
    [InlineData(2.5, Level.Red)]
    public void Loss_Levels_Theory(double loss, Level? expected)
    {
        DeviceRowMapper.Live(Status(Reachability.Up) with { Live = Live(38.7, loss, 6.3) }, s_now).LossLevel.Should().Be(expected);
    }

    [Theory]
    [InlineData("2026-11-28T09:12:00Z", "today 09:12")]
    [InlineData("2026-11-27T20:00:00Z", "yesterday")]
    [InlineData("2026-11-25T09:00:00Z", "3 days ago")]
    [InlineData("2026-11-12T09:00:00Z", "12 Nov")]
    [InlineData("2025-11-12T09:00:00Z", "12 Nov 2025")]
    public void LastThroughput_WhenTexts_Theory(string atUtc, string when)
    {
        var live = Live(12.4, 0, 0.9) with { LastForwardMbps = 482, LastReverseMbps = 471, LastThroughputUtc = DateTimeOffset.Parse(atUtc, System.Globalization.CultureInfo.InvariantCulture) };

        var cell = DeviceRowMapper.LastThroughput(Status(Reachability.Up) with { Live = live }, s_now, s_zone);

        cell.Should().Be(new ThroughputCell("482 / 471 Mbit/s", when, IsMissing: false, IsMuted: false));
    }

    [Fact]
    public void LastThroughput_None_ShowsDash()
    {
        DeviceRowMapper.LastThroughput(Status(Reachability.Up) with { Live = Live(12.4, 0, 0.9) }, s_now, s_zone)
            .Should().Be(new ThroughputCell("—", null, IsMissing: true, IsMuted: false));
        DeviceRowMapper.LastThroughput(Status(Reachability.Up), s_now, s_zone).IsMissing.Should().BeTrue();
    }

    [Fact]
    public void LastThroughput_RowNotUp_Muted()
    {
        var live = Live(null, null, null) with { LastForwardMbps = 950, LastReverseMbps = 948, LastThroughputUtc = s_now.AddDays(-3) };

        var cell = DeviceRowMapper.LastThroughput(Status(Reachability.NotRunning) with { Live = live }, s_now, s_zone);

        cell.Should().Be(new ThroughputCell("950 / 948 Mbit/s", "3 days ago", IsMissing: false, IsMuted: true));
    }

    public static TheoryData<ClockStatus, Reachability, string, ClockStatusKind> ClockCases() => new()
    {
        { new ClockStatus(ClockStatusKind.Synced, 1.1, null), Reachability.Up, "±1.1 ms", ClockStatusKind.Synced },
        { new ClockStatus(ClockStatusKind.Unverified, null, "No time server"), Reachability.Degraded, "Unverified", ClockStatusKind.Unverified },
        { new ClockStatus(ClockStatusKind.OutOfSync, 40, "Off by 40 ms"), Reachability.Up, "Out of sync", ClockStatusKind.OutOfSync },
        { ClockStatus.Unknown, Reachability.Up, "—", ClockStatusKind.Unknown },
        { new ClockStatus(ClockStatusKind.Synced, 1.1, null), Reachability.NotRunning, "—", ClockStatusKind.Unknown },
        { new ClockStatus(ClockStatusKind.Unverified, null, null), Reachability.Unreachable, "Unverified", ClockStatusKind.Unverified },
        { new ClockStatus(ClockStatusKind.Synced, 1.1, null), Reachability.Revoked, "—", ClockStatusKind.Unknown },
    };

    [Theory]
    [MemberData(nameof(ClockCases))]
    public void Clock_EachKindAndPeerDown_Theory(ClockStatus clock, Reachability reachability, string text, ClockStatusKind kind)
    {
        DeviceRowMapper.Clock(clock, reachability).Should().Be(new ClockCell(text, kind));
    }

    private static PeerDevice Peer(string address) => FakePeerDirectory.NewPeer("Branch-02") with { AdvertisedAddress = address };

    private static PeerStatus Status(Reachability reachability) => FakePeerDirectory.NewStatus(reachability);

    private static LiveLinkSummary Live(double? rtt, double? loss, double? jitter) =>
        new(rtt, loss, 0, 3000, jitter, null, null, null, s_now.AddSeconds(-5), false, "HQ");

    // BusyInfo is in scope so a busy peer reads exactly like an idle one here (Busy is not a Run test reason, FEATURES 2.4).
    private static BusyInfo Busy() => new("r.singh", "Branch-03", s_now.AddMinutes(1));

    [Fact]
    public void Live_PeerBusy_SameCells()
    {
        var idle = Status(Reachability.Up) with { Live = Live(12.4, 0, 0.9) };

        DeviceRowMapper.Live(idle with { Busy = Busy() }, s_now).Should().Be(DeviceRowMapper.Live(idle, s_now));
    }
}
