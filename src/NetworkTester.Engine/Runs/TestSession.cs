using System.Net;
using System.Threading.Channels;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Clock;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Runs;

/// <summary>
/// The initiator's <see cref="ITestSession"/> for one granted test. The run's connection reader hands it the peer's
/// Progress frames (a bounded queue that drops the oldest: a runner that does not read them must never stall the
/// connection) and its Result chunks, merged by <see cref="ResultMapper"/> once the last one arrives. For the peer clock
/// cross-check (PRP 12 G10) it keeps every clock anchor the peer's Progress carried and a local anchor taken as each
/// frame arrives (about once a second while the session lives).
/// </summary>
internal sealed class TestSession : ITestSession
{
    private const int ProgressCapacity = 64;

    private readonly byte[] _macKey;
    private readonly Channel<ProgressBody> _progress = Channel.CreateBounded<ProgressBody>(new BoundedChannelOptions(ProgressCapacity)
    {
        FullMode = BoundedChannelFullMode.DropOldest,
        SingleReader = false,
        SingleWriter = true,
    });

    private readonly TaskCompletionSource<ResponderReport> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<ResultBody> _chunks = [];
    private readonly Lock _anchorLock = new();
    private readonly List<ClockAnchorDto> _localAnchors = [];
    private readonly List<ClockAnchorDto> _peerAnchors = [];
    private readonly TimeProvider _time;

    public TestSession(
        RunId runId,
        TestKind kind,
        SessionToken token,
        byte[] macKey,
        IPAddress peerAddress,
        int peerDataPort,
        string localName,
        string peerName,
        IMonotonicClock clock,
        TimeProvider time,
        ILoadContext load)
    {
        RunId = runId;
        Kind = kind;
        Token = token;
        _macKey = macKey;
        PeerAddress = peerAddress;
        PeerDataPort = peerDataPort;
        LocalName = localName;
        PeerName = peerName;
        Clock = clock;
        _time = time;
        Load = load;
        _localAnchors.Add(ClockAnchors.Now(clock, time));
    }

    public RunId RunId { get; }

    public TestKind Kind { get; }

    public SessionToken Token { get; }

    public ReadOnlyMemory<byte> MacKey => _macKey;

    public IPAddress PeerAddress { get; }

    public int PeerDataPort { get; }

    public string LocalName { get; }

    public string PeerName { get; }

    public IMonotonicClock Clock { get; }

    public ILoadContext Load { get; }

    public bool HasResult => _result.Task.IsCompleted;

    internal IReadOnlyList<ClockAnchorDto> LocalAnchors
    {
        get
        {
            lock (_anchorLock)
            {
                return [.. _localAnchors];
            }
        }
    }

    internal IReadOnlyList<ClockAnchorDto> PeerAnchors
    {
        get
        {
            lock (_anchorLock)
            {
                return [.. _peerAnchors];
            }
        }
    }

    public async Task<ProgressBody?> NextPeerProgressAsync(CancellationToken ct)
    {
        try
        {
            return await _progress.Reader.ReadAsync(ct).ConfigureAwait(false);
        }
        catch (ChannelClosedException)
        {
            return null;
        }
    }

    public Task<ResponderReport> PeerResultAsync(CancellationToken ct) => _result.Task.WaitAsync(ct);

    public void DeliverProgress(ProgressBody progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        lock (_anchorLock)
        {
            _localAnchors.Add(ClockAnchors.Now(Clock, _time));
            if (progress.ClockAnchor is { WallUtcNs: > 0, MonotonicNs: >= 0 } anchor)
            {
                _peerAnchors.Add(anchor);
            }
        }

        _progress.Writer.TryWrite(progress);
    }

    /// <summary>One Result chunk; the last one completes <see cref="PeerResultAsync"/> (a bad set of chunks faults it).</summary>
    public void DeliverResult(ResultBody body)
    {
        ArgumentNullException.ThrowIfNull(body);
        _chunks.Add(body);
        if (body.Last is false)
        {
            return;
        }

        try
        {
            _result.TrySetResult(ResultMapper.Merge(_chunks));
        }
        catch (InvalidDataException ex)
        {
            _result.TrySetException(ex);
        }
    }

    /// <summary>The phase is over: no more Progress; a Result that never came fails with <paramref name="reason"/>.</summary>
    public void End(Exception reason)
    {
        _progress.Writer.TryComplete();
        _result.TrySetException(reason);
        _ = _result.Task.Exception;
    }
}
