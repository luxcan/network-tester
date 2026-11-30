using System.Net;
using System.Threading.Channels;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.SelfTest;

/// <summary>
/// The initiator half of one self-test part (PRP 13): the runner talks to this device's own data port at
/// <see cref="PeerAddress"/>; the responder's Progress frames come through the in-process channel its
/// <see cref="LoopbackResponderSession"/> writes, and its report through <see cref="Complete"/>.
/// </summary>
internal sealed class LoopbackTestSession : ITestSession
{
    private const int ProgressCapacity = 64;

    private readonly Channel<ProgressBody> _progress = Channel.CreateBounded<ProgressBody>(new BoundedChannelOptions(ProgressCapacity)
    {
        FullMode = BoundedChannelFullMode.DropOldest,
        SingleReader = false,
        SingleWriter = true,
    });

    private readonly TaskCompletionSource<ResponderReport> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly byte[] _macKey;

    public LoopbackTestSession(RunId runId, SessionToken token, byte[] macKey, IPAddress target, int dataPort, string localName, IMonotonicClock clock)
    {
        ArgumentNullException.ThrowIfNull(macKey);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentException.ThrowIfNullOrWhiteSpace(localName);
        ArgumentNullException.ThrowIfNull(clock);
        RunId = runId;
        Token = token;
        _macKey = macKey;
        PeerAddress = target;
        PeerDataPort = dataPort;
        LocalName = localName;
        Clock = clock;
    }

    public RunId RunId { get; }

    public SessionToken Token { get; }

    public ReadOnlyMemory<byte> MacKey => _macKey;

    public IPAddress PeerAddress { get; }

    public int PeerDataPort { get; }

    public string LocalName { get; }

    /// <summary>The far end is this device.</summary>
    public string PeerName => LocalName;

    public IMonotonicClock Clock { get; }

    public ILoadContext Load { get; } = new LoadContext();

    /// <summary>Where the responder half writes its Progress frames.</summary>
    public ChannelWriter<ProgressBody> ProgressWriter => _progress.Writer;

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

    /// <summary>The responder half ended: its report, or the fault that ended it; no more Progress.</summary>
    public void Complete(Task<ResponderReport> served)
    {
        ArgumentNullException.ThrowIfNull(served);
        _progress.Writer.TryComplete();
        if (served.IsCompletedSuccessfully)
        {
            _result.TrySetResult(served.Result);
        }
        else
        {
            _result.TrySetException(served.Exception?.InnerException ?? new OperationCanceledException("The self-test was stopped."));
        }
    }
}
