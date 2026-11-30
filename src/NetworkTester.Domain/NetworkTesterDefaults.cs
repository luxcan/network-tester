namespace NetworkTester.Domain;

/// <summary>
/// The ONE defaults location (FEATURES 2.1 Defaults): every port, rate, duration, size, cap, threshold and
/// retention the product starts from. Nothing else in <c>src/</c> types one of these numbers.
/// </summary>
public static class NetworkTesterDefaults
{
    // Ports (FEATURES 2.1)
    public const int ControlPort = 47200;
    public const int DataPort = 47201;

    // UDP echo (FEATURES 2.3.1, M-1, M-9)
    public const int EchoRatePps = 50;
    public const int EchoSmallPayloadBytes = 72;
    public const int EchoLargePayloadBytes = 1300;
    public const int EchoLargeEvery = 10;
    public const int EchoMinPayloadBytes = 72;
    public const int EchoMaxPayloadBytesIPv4 = 1472;
    public const int EchoMaxPayloadBytesIPv6 = 1452;
    public const int EchoWarmupProbes = 5;
    public static readonly TimeSpan EchoLateThreshold = TimeSpan.FromSeconds(3);
    public const int EchoMaxRatePps = 1000;
    public const int EchoReceiveBufferBytes = 4 * 1024 * 1024;
    public const int EchoDscp = 0;
    public const int MaxDscp = 63;
    public const int UdpIPv4OverheadBytes = 28;
    public const int UdpIPv6OverheadBytes = 48;
    public static readonly TimeSpan QuickCheckDuration = TimeSpan.FromSeconds(30);

    // Latency profile (FEATURES 2.4)
    public static readonly TimeSpan LatencyDefaultDuration = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan LatencyMinDuration = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan LatencyMaxDuration = TimeSpan.FromHours(24);

    // TCP connect (FEATURES 2.3.2, M-12). Timeout = InitialRto x 3 + 1 s.
    public const int ConnectAttempts = 10;
    public static readonly TimeSpan ConnectInterval = TimeSpan.FromMilliseconds(500);
    public static readonly TimeSpan DefaultInitialRto = TimeSpan.FromSeconds(3);
    public const int ConnectTimeoutRtoMultiplier = 3;
    public static readonly TimeSpan ConnectTimeoutExtra = TimeSpan.FromSeconds(1);
    public const int MaxConnectAttempts = 10;
    public static readonly TimeSpan MinConnectInterval = TimeSpan.FromMilliseconds(100);
    public static readonly TimeSpan MaxConnectInterval = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan MaxConnectTimeout = TimeSpan.FromSeconds(60);

    // TCP throughput (FEATURES 2.3.3, 2.4, 2.7.2)
    public const int BlankLinkSpeedCapMbps = 100;
    public const int MaxLinkSpeedMbps = 100_000; // Edit device: the largest link speed accepted (PRP 17 § 8 Q4)
    public const int ThroughputMinRateMbps = 1;
    public static readonly TimeSpan ThroughputDefaultDurationPerDirection = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan ThroughputMinDurationPerDirection = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan ThroughputMaxDurationPerDirection = TimeSpan.FromHours(1);
    public static readonly TimeSpan ThroughputOmit = TimeSpan.FromSeconds(2);
    public const int ThroughputStreams = 4;
    public const int ThroughputMaxStreamsExpert = 16;
    public const int ThroughputWriteBytes = 128 * 1024;
    public const int ThroughputMaxWriteBytes = 1024 * 1024;
    public const int ThroughputMaxWindowOverrideBytes = 16 * 1024 * 1024;
    public const int LoadWarningPercent = 50;
    public static readonly TimeSpan LongLoadThreshold = TimeSpan.FromMinutes(5);

    // Latency under load (FEATURES 2.3.4, M-13.1)
    public const int LoadedEchoRatePps = 20;
    public static readonly TimeSpan LatencyAfterLoadDuration = TimeSpan.FromSeconds(5);

    // Commission link estimate: connect time, Find MTU and saving on top of the timed parts (TestModal mockup)
    public static readonly TimeSpan CommissionExtraEstimate = TimeSpan.FromSeconds(15);

    // Path MTU (FEATURES 2.3.8, M-14)
    public const int MtuFloorPayloadIPv4 = 548;
    public const int MtuFloorPayloadIPv6 = 1232;
    public const int MtuCeilingPayloadIPv4 = 1472;
    public const int MtuCeilingPayloadIPv6 = 1452;
    public const int MtuMaxProbeBytesIPv4 = 8972;
    public const int MtuMaxProbeBytesIPv6 = 8952;
    public const int MtuTriesPerSize = 3;
    public static readonly TimeSpan MtuMinPerTryTimeout = TimeSpan.FromMilliseconds(300);
    public const int MtuPerTryRttMultiplier = 3;
    public const int StandardMtuBytes = 1500;
    public const int MaxMtuTriesPerSize = 3;
    public static readonly TimeSpan MaxMtuPerTryTimeout = TimeSpan.FromSeconds(10);

    /// <summary>PRP 11 G4: the per-try timeout when the run measured no idle latency first.</summary>
    public static readonly TimeSpan MtuPerTryTimeoutWithoutLatency = TimeSpan.FromSeconds(1);

    /// <summary>PRP 11 G5 / §8 Q3: at most one MTU probe per 50 ms (≤ 20 pps, ≈ 235 kbit/s at 1,472 B: a light session).</summary>
    public static readonly TimeSpan MtuProbeSpacing = TimeSpan.FromMilliseconds(50);

    /// <summary>PRP 11 §8 Q3: the MTU probes one session may send per second (20 pps, admitted at × 1.2 by the responder).</summary>
    public const int MtuProbeRatePps = 20;

    // Responder limits (FEATURES 2.7.2, 2.7.3, P-9)
    public const int MaxHeavyTestsPerHour = 6;
    public const int MaxLightLatencySessions = 8;
    public static readonly TimeSpan MaxLightLatencyDuration = TimeSpan.FromHours(24);
    public static readonly TimeSpan MaxHeavyLatencyDuration = TimeSpan.FromHours(1);
    public const int HeavyFloorBitsPerSecond = 256_000;
    public const double HeavyLinkFraction = 0.01;
    public static readonly TimeSpan HeavyLeaseExtra = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan DeadManExtra = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan SessionExpiryExtra = TimeSpan.FromSeconds(10);

    // Control channel and peers (FEATURES 2.2, 2.7.1, P-5, P-13)
    public static readonly TimeSpan HandshakeTimeout = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan ControlConnectTimeout = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan ControlIdleTimeout = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan PingInterval = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan DegradedAfter = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan UnreachableAfter = TimeSpan.FromMinutes(2);
    public const int MaxControlConnections = 8;
    public const int HandshakeFailuresPerMinute = 5;

    /// <summary>TLS handshakes in progress at once before any identity is known: all sources, then one source IP.</summary>
    public const int MaxPendingHandshakes = 64;
    public const int MaxPendingHandshakesPerSource = 16;
    public static readonly TimeSpan CloseFlushTimeout = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan StopWithin = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan PeerLinkRedialMin = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan PeerLinkRedialMax = TimeSpan.FromSeconds(60);

    // Pairing (FEATURES 2.1)
    public const int PairingCodeDigits = 8;
    public static readonly TimeSpan PairingCodeLifetime = TimeSpan.FromMinutes(10);
    public const int PairingMaxWrongTries = 5;
    public static readonly TimeSpan PairingExchangeTimeout = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan PairingDialBackTimeout = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan PairingPendingPinLifetime = TimeSpan.FromSeconds(30);

    // Settings › Firewall "Check reachability" (PRP 20): the asker waits 20 s for the report; the asked device dials back
    // once, makes one TCP connect to the data port (3 s timeout) and sends 3 small UDP echoes at 5 pps (late after 1 s).
    public static readonly TimeSpan ReachabilityCheckTimeout = TimeSpan.FromSeconds(20);
    public static readonly TimeSpan ReachabilityAnswerWithin = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan ReachabilityConnectTimeout = TimeSpan.FromSeconds(3);
    public const int ReachabilityEchoRatePps = 5;
    public static readonly TimeSpan ReachabilityEchoDuration = TimeSpan.FromMilliseconds(600);
    public static readonly TimeSpan ReachabilityEchoLateThreshold = TimeSpan.FromSeconds(1);

    // Monitoring (FEATURES 2.4, M-22)
    public const int MonitoringRatePps = 10;
    public const int MonitoringMeteredRatePps = 1;
    public static readonly TimeSpan OutageMinDuration = TimeSpan.FromSeconds(3);

    // Monitoring details (PRP 14): 1 h segments on the peer link, the minute's wait for the responder's chunk, live window
    public static readonly TimeSpan MonitoringSegmentLength = TimeSpan.FromHours(1);
    public static readonly TimeSpan MonitoringNextSegmentLead = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan MonitoringStartLead = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan MonitoringFirstStartMinLead = TimeSpan.FromSeconds(7);
    public static readonly TimeSpan MonitoringChunkWait = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan MonitoringSettleSlack = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan MonitoringChunkEmitSlack = TimeSpan.FromMilliseconds(1_500);
    public static readonly TimeSpan MonitoringLiveWindow = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan MonitoringStaleAfter = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan MonitoringLiveMaxAge = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan MonitoringRetryAfterRefusal = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan MonitoringStallThreshold = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan MonitoringHistoryMinuteRangeMax = TimeSpan.FromHours(24);
    public static readonly TimeSpan MeteredRecheckInterval = TimeSpan.FromMinutes(15);
    public const int MonitoringProbeBytes = 72;
    public const int MaxMonitoringSessionsPerPeer = 2;

    // Clock (FEATURES 2.3.11, M-19)
    public static readonly TimeSpan ClockCheckInterval = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan ClockMaxSyncAge = TimeSpan.FromHours(2);
    public const double ClockMaxOffsetMs = 10;
    public static readonly TimeSpan TimeStepThreshold = TimeSpan.FromMilliseconds(200);
    public static readonly TimeSpan TimeStepWindow = TimeSpan.FromSeconds(60);

    // Clock check details (PRP 12): SNTP query, freshness, peer cross-check (M-19)
    public static readonly TimeSpan SntpTimeout = TimeSpan.FromSeconds(1);
    public const int SntpAttempts = 3;
    public const int SntpPort = 123;
    public static readonly TimeSpan SntpStaleAfter = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan PeerEvidenceMaxAge = TimeSpan.FromHours(1);
    public static readonly TimeSpan PeerOffsetWindow = TimeSpan.FromSeconds(10);
    public const double PeerOffsetFastestFraction = 0.10;
    public const int PeerOffsetMinSamples = 20;
    public const int PeerOffsetMinKept = 5;
    public static readonly TimeSpan PeerOffsetMinSpanForDrift = TimeSpan.FromSeconds(60);
    public const int PeerOffsetMinWindowsForDrift = 3;
    public static readonly TimeSpan ClockRecheckAfterStep = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan ClockObserveInterval = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan PeerStatusMinInterval = TimeSpan.FromSeconds(10);

    // Self-test (FEATURES 2.8, M-21)
    public static readonly TimeSpan SelfTestEchoDuration = TimeSpan.FromSeconds(10);
    public const int SelfTestEchoRatePps = 1000;
    public static readonly TimeSpan SelfTestThroughputDuration = TimeSpan.FromSeconds(5);
    public const int SelfTestThroughputStreams = 4;
    public static readonly TimeSpan SelfTestEchoLateThreshold = TimeSpan.FromMilliseconds(500);
    public static readonly TimeSpan SelfTestThroughputOmit = TimeSpan.FromSeconds(1);
    public const int SelfTestThroughputRateMbps = 100_000;
    public static readonly TimeSpan SelfTestSettleDelay = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan SelfTestBusyRetry = TimeSpan.FromMinutes(1);
    public const double SelfTestMinPpsFraction = 0.95;

    // Host metrics (M-20, PRP 13)
    public static readonly TimeSpan HostSampleInterval = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan NicDuplexTimeout = TimeSpan.FromSeconds(2);
    public const int ScheduleBatchingFromPps = 500;

    // Calls thresholds (FEATURES 2.1 Defaults, M-15): CallsThresholds.Provisional (PRP 04) is built from these
    public const int CallsThresholdsVersion = 1;
    public const double CallsMaxLossPercent = 1.0;
    public const double CallsMaxGapMs = 200;
    public const double CallsMaxRttP95Ms = 300;
    public const double CallsMaxPdvMs = 50;
    public const double CallsMaxDirectionalJitterMs = 30;

    // Storage and retention (FEATURES 2.5, 2.7.9, 2.8)
    public const long DiskBudgetBytes = 5L * 1000 * 1000 * 1000;
    public const long FreeFloorBytes = 2L * 1000 * 1000 * 1000;
    public static readonly TimeSpan RawSampleRetention = TimeSpan.FromDays(30);
    public static readonly TimeSpan MinuteRollupRetention = TimeSpan.FromDays(30);
    public static readonly TimeSpan HourlyRollupRetention = TimeSpan.FromDays(730);
    public static readonly TimeSpan ActivityRetention = TimeSpan.FromDays(180);

    // Retention not set by FEATURES (PRP 05 § 8 Q2, Q4): per-second records and closed gaps live as long as the
    // hourly rollups they explain; clock checks as long as raw samples.
    public static readonly TimeSpan PerSecondSampleRetention = HourlyRollupRetention;
    public static readonly TimeSpan GapRetention = HourlyRollupRetention;
    public static readonly TimeSpan ClockCheckRetention = RawSampleRetention;
    public const int LogMaxRows = 100_000;
    public static readonly TimeSpan RefusedConnectionsAggregation = TimeSpan.FromMinutes(5);
}
