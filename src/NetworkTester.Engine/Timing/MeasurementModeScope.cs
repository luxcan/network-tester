using System.Runtime;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Timing;

/// <summary>
/// The measurement mode held while any run measures (PRP 09 G13): GC latency <see cref="GCLatencyMode.SustainedLowLatency"/>,
/// the process power-throttling opt-out and keep-awake. Ref-counted by its <see cref="Factory"/>: the first
/// <see cref="Factory.Enter"/> sets everything, the last <see cref="Dispose"/> restores the saved GC mode and releases
/// keep-awake, so overlapping runs never leave the process stuck or drop the mode mid-run.
/// </summary>
public sealed class MeasurementModeScope : IDisposable
{
    private readonly Factory _owner;
    private int _disposed;

    private MeasurementModeScope(Factory owner) => _owner = owner;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _owner.Exit();
        }
    }

    /// <summary>One per engine (a singleton): public because the runners' public constructors take it (gap C-G17).</summary>
    public sealed class Factory
    {
        private const string KeepAwakeReason = "Network Tester is measuring a link";

        private readonly IProcessTimingPolicy _timing;
        private readonly IKeepAwake _keepAwake;
        private readonly Lock _lock = new();
        private int _count;
        private GCLatencyMode _saved;
        private IDisposable? _awake;

        public Factory(IProcessTimingPolicy timing, IKeepAwake keepAwake)
        {
            ArgumentNullException.ThrowIfNull(timing);
            ArgumentNullException.ThrowIfNull(keepAwake);
            _timing = timing;
            _keepAwake = keepAwake;
        }

        /// <summary>Scopes currently open (tests).</summary>
        internal int ActiveCount
        {
            get
            {
                lock (_lock)
                {
                    return _count;
                }
            }
        }

        public MeasurementModeScope Enter()
        {
            lock (_lock)
            {
                if (_count++ == 0)
                {
                    _saved = GCSettings.LatencyMode;
                    GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;
                    _timing.OptOutOfPowerThrottling();
                    _awake = _keepAwake.Acquire(KeepAwakeReason);
                }
            }

            return new MeasurementModeScope(this);
        }

        internal void Exit()
        {
            lock (_lock)
            {
                if (--_count == 0)
                {
                    GCSettings.LatencyMode = _saved;
                    _awake?.Dispose();
                    _awake = null;
                }
            }
        }
    }
}
