using System.Net;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain;
using NetworkTester.Domain.Clock;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Timing;

namespace NetworkTester.Engine.HostMetrics;

/// <summary>
/// One host sample a second for the whole of a run, on the initiator AND the responder (M-20, PRP 13): the route to the
/// peer is described once (on a pool thread: it may wait for WMI) and one read primes the deltas, then each tick reads <see cref="IHostMetricsSource"/>
/// with the engine's cumulative test bytes, adds PRP 12's clock text and the pacing threads' CPU, polls the session
/// lock for the "Minimised / locked" badge and hands the sample on. Ordinary background work, never a measurement thread.
/// </summary>
public sealed partial class HostMetricsSampler
{
    private static readonly long s_minFirstIntervalNs = (long)NetworkTesterDefaults.HostSampleInterval.TotalNanoseconds / 2;

    private readonly IHostMetricsSource _source;
    private readonly PacingCpuMeter _pacing;
    private readonly InteractiveStateTracker _interactive;
    private readonly TimeProvider _time;
    private readonly IMonotonicClock _clock;
    private readonly ILogger<HostMetricsSampler> _logger;

    public HostMetricsSampler(
        IHostMetricsSource source,
        PacingCpuMeter pacing,
        InteractiveStateTracker interactive,
        TimeProvider timeProvider,
        IMonotonicClock clock,
        ILogger<HostMetricsSampler> logger)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(pacing);
        ArgumentNullException.ThrowIfNull(interactive);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(logger);
        _source = source;
        _pacing = pacing;
        _interactive = interactive;
        _time = timeProvider;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Starts 1 s sampling for one run; each sample goes to <paramref name="onSample"/> on a pool thread. Disposing stops
    /// it: no sample is delivered after <see cref="IAsyncDisposable.DisposeAsync"/> has completed.
    /// </summary>
    public IAsyncDisposable Start(RunId runId, IPAddress peer, TestTrafficMeter traffic, Func<ClockStatus> clockText, Action<HostMetricsSample> onSample)
    {
        ArgumentNullException.ThrowIfNull(peer);
        ArgumentNullException.ThrowIfNull(traffic);
        ArgumentNullException.ThrowIfNull(clockText);
        ArgumentNullException.ThrowIfNull(onSample);

        // Created here, not in the loop: a tick that comes before the loop first waits is still delivered.
        var timer = new PeriodicTimer(NetworkTesterDefaults.HostSampleInterval, _time);
        var subscription = new Subscription(timer);
        subscription.Loop = Task.Run(() => LoopAsync(runId, peer, traffic, clockText, onSample, timer, subscription.Token), CancellationToken.None);
        return subscription;
    }

    private async Task LoopAsync(
        RunId runId, IPAddress peer, TestTrafficMeter traffic, Func<ClockStatus> clockText, Action<HostMetricsSample> onSample, PeriodicTimer timer, CancellationToken ct)
    {
        var nic = Describe(runId, peer);
        var failed = !Prime(runId, nic, traffic);
        var primedNs = _clock.NowNs();
        var first = true;
        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                // G11: a tick that fell due while the route was described (WMI may take up to 2 s) comes right after the
                // priming read; its deltas would cover a few ms. It is skipped, so every sample spans at least half a second.
                if (first && _clock.NowNs() - primedNs < s_minFirstIntervalNs)
                {
                    first = false;
                    continue;
                }

                first = false;
                HostMetricsSample sample;
                try
                {
                    var bytes = traffic.Snapshot();
                    sample = _source.Sample(nic, bytes.BytesIn, bytes.BytesOut) with
                    {
                        ClockText = clockText().DisplayText,
                        PacingCpuPct = _pacing.CurrentPercentOfOneCore(),
                    };
                    _interactive.PollLocked(_source.IsSessionLocked(), _clock.NowNs());
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // A counter that cannot be read this second costs that second only; logged once per run.
                    if (!failed)
                    {
                        var error = ex.GetType().Name;
                        LogSampleFailed(_logger, runId, error, ex);
                        failed = true;
                    }

                    continue;
                }

                if (!ct.IsCancellationRequested)
                {
                    onSample(sample);
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Disposed: the run is over.
        }
    }

    /// <summary>One read thrown away, so the first second's deltas start now, not at the source's last read.</summary>
    private bool Prime(RunId runId, NicFacts nic, TestTrafficMeter traffic)
    {
        try
        {
            var bytes = traffic.Snapshot();
            _source.Sample(nic, bytes.BytesIn, bytes.BytesOut);
            return true;
        }
        catch (Exception ex)
        {
            var error = ex.GetType().Name;
            LogSampleFailed(_logger, runId, error, ex);
            return false;
        }
    }

    private NicFacts Describe(RunId runId, IPAddress peer)
    {
        try
        {
            var nic = _source.DescribeRouteTo(peer);
            LogRoute(_logger, runId, nic.Name, nic.SpeedBps, nic.Connection);
            return nic;
        }
        catch (Exception ex)
        {
            // No route facts: the samples still carry CPU, drops and retransmits; the card fields stay empty.
            var error = ex.GetType().Name;
            LogRouteFailed(_logger, runId, error, ex);
            return NicFacts.None with { }; // this run's own instance: the source keys its previous counters by it
        }
    }

    [LoggerMessage(EventId = 13000, Level = LogLevel.Information, Message = "Run {RunId}: host metrics on {Nic} ({SpeedBps} bit/s, {Connection})")]
    private static partial void LogRoute(ILogger logger, RunId runId, string nic, long speedBps, ConnectionKind connection);

    [LoggerMessage(EventId = 13001, Level = LogLevel.Warning, Message = "Run {RunId}: the route to the peer could not be described: {Error}")]
    private static partial void LogRouteFailed(ILogger logger, RunId runId, string error, Exception exception);

    [LoggerMessage(EventId = 13002, Level = LogLevel.Warning, Message = "Run {RunId}: a host sample could not be read: {Error}")]
    private static partial void LogSampleFailed(ILogger logger, RunId runId, string error, Exception exception);

    /// <summary>One run's sampling; disposing cancels the loop and waits for it.</summary>
    private sealed class Subscription(PeriodicTimer timer) : IAsyncDisposable
    {
        private readonly CancellationTokenSource _cancel = new();
        private int _disposed;

        public CancellationToken Token => _cancel.Token;

        public Task? Loop { get; set; }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            await _cancel.CancelAsync().ConfigureAwait(false);
            timer.Dispose();
            if (Loop is { } loop)
            {
                await loop.ConfigureAwait(false);
            }

            _cancel.Dispose();
        }
    }
}
