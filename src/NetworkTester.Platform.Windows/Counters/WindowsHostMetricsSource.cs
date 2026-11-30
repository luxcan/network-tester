using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Timing;
using NetworkTester.Platform.Windows.Interop;
using NetworkTester.Platform.Windows.Network;
using NetworkTester.Platform.Windows.Power;

namespace NetworkTester.Platform.Windows.Counters;

/// <summary>
/// Windows host metrics (M-20, PRP 13), no admin and no performance-counter names (G1): per-core CPU from
/// <c>NtQuerySystemInformation</c>, the app's CPU from <c>GetProcessTimes</c>, the route's card from
/// <c>GetBestInterfaceEx</c> + <c>GetIfEntry2</c>, duplex from WMI once per run, UDP drops and TCP retransmits from IP
/// Helper, the Wi-Fi signal from Native Wifi. Every rate is divided by the measured interval (G11). Several runs may
/// sample at once: the system-wide figures are re-read at most every half second (a call sooner reuses them), and each
/// caller — keyed by the <see cref="NicFacts"/> instance its <see cref="DescribeRouteTo"/> returned — keeps its own
/// previous card and UDP/TCP counters, so the counts in its samples (drops, errors, discards) cover its own seconds
/// however the callers interleave. Thread-safe.
/// </summary>
internal sealed partial class WindowsHostMetricsSource : IHostMetricsSource, IDisposable
{
    private const double PercentPerUnit = 100;
    private const double BitsPerByte = 8;
    private const long NanosecondsPerSecond = 1_000_000_000;
    private const long NanosecondsPerFileTimeTick = 100;
    private const long ReuseSystemWithinNs = NanosecondsPerSecond / 2;

    private readonly IMonotonicClock _clock;
    private readonly TimeProvider _time;
    private readonly AdapterDuplexReader _duplex;
    private readonly ILogger<WindowsHostMetricsSource> _logger;
    private readonly ProcessorTimesReader _processors = new();
    private readonly IpStatisticsReader _ip;
    private readonly WlanSignalReader _wlan = new();
    private readonly Lock _lock = new();
    private readonly ConditionalWeakTable<NicFacts, CallerState> _callers = new();
    private SystemState? _system;
    private SystemFigures _figures;
    private IpStatisticsReader.Counters _ipCounters;
    private bool _groupLogged;

    public WindowsHostMetricsSource(IMonotonicClock clock, TimeProvider time, AdapterDuplexReader duplex, ILogger<WindowsHostMetricsSource> logger)
        : this(clock, time, duplex, logger, new IpStatisticsReader())
    {
    }

    /// <summary>Tests script the UDP/TCP counters.</summary>
    internal WindowsHostMetricsSource(IMonotonicClock clock, TimeProvider time, AdapterDuplexReader duplex, ILogger<WindowsHostMetricsSource> logger, IpStatisticsReader ip)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(duplex);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(ip);
        _clock = clock;
        _time = time;
        _duplex = duplex;
        _logger = logger;
        _ip = ip;
    }

    public unsafe NicFacts DescribeRouteTo(IPAddress peer)
    {
        ArgumentNullException.ThrowIfNull(peer);
        var address = new IPEndPoint(peer, 0).Serialize();
        var bytes = address.Buffer.Span[..address.Size].ToArray();
        uint index;
        uint error;
        fixed (byte* sockaddr = bytes)
        {
            error = HostMetricsNativeMethods.GetBestInterfaceEx(sockaddr, out index);
        }

        if (error != HostMetricsNativeMethods.NoError || InterfaceCounters.Read(index) is not { } card)
        {
            LogNoRoute(_logger, (int)error);

            // A copy, not the shared value: the instance is this caller's key for its previous counters.
            return NicFacts.None with { };
        }

        var (connection, vpn) = AdapterClassifier.Classify(card.Type, card.PhysicalMediumType, card.Description);
        var name = card.Alias.Length > 0 ? card.Alias : card.Description;
        var signal = connection == ConnectionKind.WiFi ? _wlan.Signal(card.InterfaceGuid) : null;
        return new NicFacts(index.ToString(CultureInfo.InvariantCulture), name, card.SpeedBps, _duplex.FullDuplex(index), connection, vpn, signal);
    }

    public HostMetricsSample Sample(NicFacts nic, long testBytesIn, long testBytesOut)
    {
        ArgumentNullException.ThrowIfNull(nic);
        lock (_lock)
        {
            var nowNs = _clock.NowNs();
            var figures = SystemFiguresAt(nowNs);
            var caller = _callers.GetOrCreateValue(nic);
            var (udpDrops, retransmitPct) = IpStatisticsReader.Deltas(caller.Ip ?? _ipCounters, _ipCounters);
            caller.Ip = _ipCounters;
            var card = CardDeltasOf(caller, nic, testBytesIn, testBytesOut, nowNs);
            var signal = nic.Connection == ConnectionKind.WiFi && card.Guid is { } guid ? _wlan.Signal(guid) : nic.WifiSignalPct;
            return new HostMetricsSample(
                _time.GetUtcNow().UtcTicks,
                figures.CpuTotalPct,
                figures.BusiestCorePct,
                figures.OwnCpuPct,
                nic.Name,
                card.SpeedBps > 0 ? card.SpeedBps : nic.SpeedBps,
                nic.FullDuplex,
                card.InBps,
                card.OutBps,
                card.OtherBps,
                card.Errors,
                card.Discards,
                udpDrops,
                retransmitPct,
                nic.Connection,
                signal,
                nic.VpnAdapterInPath,
                string.Empty);
        }
    }

    public bool IsSessionLocked() => SessionLockState.IsLocked();

    public void Dispose() => _wlan.Dispose();

    /// <summary>"Other traffic": the card's bits less the test's, never below 0 (G6).</summary>
    internal static long OtherTrafficBps(long cardInBps, long cardOutBps, long testBps) => Math.Max(0, cardInBps + cardOutBps - testBps);

    /// <summary>The app's CPU as % of the whole machine (G4: all cores = 100 %).</summary>
    internal static double OwnCpuPercent(long processDeltaNs, long wallDeltaNs, int logicalProcessors) =>
        wallDeltaNs <= 0 || logicalProcessors <= 0 ? 0 : Math.Clamp(processDeltaNs * PercentPerUnit / ((double)wallDeltaNs * logicalProcessors), 0, PercentPerUnit);

    /// <summary>A 64-bit card counter's growth; 0 when it went backwards (the card was reset).</summary>
    private static long Growth(ulong previous, ulong current) => current >= previous ? (long)Math.Min(current - previous, long.MaxValue) : 0;

    private static long PerSecond(long delta, long intervalNs) => intervalNs <= 0 ? 0 : (long)(Math.Max(0, delta) * BitsPerByte * NanosecondsPerSecond / intervalNs);

    private static long ProcessCpuNs() =>
        HostMetricsNativeMethods.GetProcessTimes(TimingNativeMethods.GetCurrentProcess(), out _, out _, out var kernel, out var user)
            ? (kernel + user) * NanosecondsPerFileTimeTick
            : throw new InvalidOperationException("GetProcessTimes failed with " + System.Runtime.InteropServices.Marshal.GetLastPInvokeError().ToString(CultureInfo.InvariantCulture) + ".");

    /// <summary>CPU and own CPU since the previous system read, and the raw UDP/TCP counters; reused within half a second.</summary>
    private SystemFigures SystemFiguresAt(long nowNs)
    {
        var previous = _system;
        if (previous is not null && nowNs - previous.AtNs < ReuseSystemWithinNs)
        {
            return _figures;
        }

        var cores = _processors.Read();
        var processNs = ProcessCpuNs();
        _ipCounters = _ip.Read();
        if (!_groupLogged && cores.Length < Environment.ProcessorCount)
        {
            // G3: SystemProcessorPerformanceInformation covers this process's processor group only.
            LogProcessorGroup(_logger, cores.Length, Environment.ProcessorCount);
            _groupLogged = true;
        }

        _system = new SystemState(nowNs, cores, processNs);
        if (previous is null)
        {
            _figures = default;
            return _figures;
        }

        var busy = ProcessorTimesReader.BusyPercents(previous.Cores, cores);
        _figures = new SystemFigures(
            busy.Length == 0 ? 0 : busy.Average(),
            busy.Length == 0 ? 0 : busy.Max(),
            OwnCpuPercent(processNs - previous.ProcessNs, nowNs - previous.AtNs, Environment.ProcessorCount));
        return _figures;
    }

    private static CardDeltas CardDeltasOf(CallerState caller, NicFacts nic, long testIn, long testOut, long nowNs)
    {
        if (!uint.TryParse(nic.InterfaceId, NumberStyles.None, CultureInfo.InvariantCulture, out var index) || InterfaceCounters.Read(index) is not { } row)
        {
            return default;
        }

        var current = new CardState(nowNs, row.InOctets, row.OutOctets, row.Errors, row.Discards, testIn, testOut);
        var previous = caller.Card;
        caller.Card = current;
        if (previous is null || previous.AtNs >= nowNs)
        {
            return new CardDeltas(row.InterfaceGuid, row.SpeedBps, 0, 0, 0, 0, 0);
        }

        var interval = nowNs - previous.AtNs;
        var inBps = PerSecond(Growth(previous.InOctets, row.InOctets), interval);
        var outBps = PerSecond(Growth(previous.OutOctets, row.OutOctets), interval);
        var testBps = PerSecond(testIn - previous.TestIn + (testOut - previous.TestOut), interval);
        return new CardDeltas(
            row.InterfaceGuid,
            row.SpeedBps,
            inBps,
            outBps,
            OtherTrafficBps(inBps, outBps, testBps),
            Growth(previous.Errors, row.Errors),
            Growth(previous.Discards, row.Discards));
    }

    [LoggerMessage(EventId = 13020, Level = LogLevel.Warning, Message = "No route to the peer was found (error {Error}); host samples carry no card figures")]
    private static partial void LogNoRoute(ILogger logger, int error);

    [LoggerMessage(EventId = 13021, Level = LogLevel.Information, Message = "CPU is read for {Read} of {Total} logical processors (one processor group)")]
    private static partial void LogProcessorGroup(ILogger logger, int read, int total);

    private sealed record SystemState(long AtNs, HostMetricsNativeMethods.ProcessorPerformance[] Cores, long ProcessNs);

    private readonly record struct SystemFigures(double CpuTotalPct, double BusiestCorePct, double OwnCpuPct);

    /// <summary>One caller's previous reads (dropped with its <see cref="NicFacts"/> when its run ends).</summary>
    private sealed class CallerState
    {
        public CardState? Card { get; set; }

        public IpStatisticsReader.Counters? Ip { get; set; }
    }

    private sealed record CardState(long AtNs, ulong InOctets, ulong OutOctets, ulong Errors, ulong Discards, long TestIn, long TestOut);

    private readonly record struct CardDeltas(Guid? Guid, long SpeedBps, long InBps, long OutBps, long OtherBps, long Errors, long Discards);
}
