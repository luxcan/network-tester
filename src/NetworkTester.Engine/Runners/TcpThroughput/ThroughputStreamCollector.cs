using System.Net.Sockets;
using NetworkTester.Engine.Runners.TcpConnect;

namespace NetworkTester.Engine.Runners.TcpThroughput;

/// <summary>
/// The responder's <see cref="ITcpStreamSink"/> for one armed throughput session: it keeps the streams whose hello has
/// the granted direction's purpose and an index below the granted count, once each; anything else, and anything after
/// <see cref="Close"/>, is reset (linger 0) and counted. Called on the data port's threads.
/// </summary>
internal sealed class ThroughputStreamCollector : ITcpStreamSink
{
    private readonly int _granted;
    private readonly uint _purpose;
    private readonly int? _windowOverrideBytes;
    private readonly Lock _lock = new();
    private readonly SortedDictionary<int, ThroughputStream> _streams = [];
    private readonly TaskCompletionSource _first = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _all = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _closed;
    private int _refused;

    public ThroughputStreamCollector(int grantedStreams, uint purpose, int? windowOverrideBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(grantedStreams);
        _granted = grantedStreams;
        _purpose = purpose;
        _windowOverrideBytes = windowOverrideBytes;
    }

    /// <summary>Completes when the first valid stream arrived.</summary>
    public Task First => _first.Task;

    /// <summary>Completes when every granted stream arrived.</summary>
    public Task All => _all.Task;

    /// <summary>Streams reset for a wrong purpose, an index at or above the grant, a second hello for an index, or lateness.</summary>
    public int Refused => Volatile.Read(ref _refused);

    public void OnStream(Socket socket, uint streamIndex, uint purpose)
    {
        ArgumentNullException.ThrowIfNull(socket);
        ThroughputStream? accepted = null;
        lock (_lock)
        {
            if (!_closed && purpose == _purpose && streamIndex < (uint)_granted && !_streams.ContainsKey((int)streamIndex)
                && TryApplyWindowOverride(socket))
            {
                accepted = new ThroughputStream(socket, (int)streamIndex);
                _streams.Add(accepted.Index, accepted);
            }
        }

        if (accepted is null)
        {
            Interlocked.Increment(ref _refused);
            new ThroughputStream(socket, 0).Abort();
            return;
        }

        _first.TrySetResult();
        lock (_lock)
        {
            if (_streams.Count == _granted)
            {
                _all.TrySetResult();
            }
        }
    }

    /// <summary>No more streams from now on; the ones that came, in index order.</summary>
    public IReadOnlyList<ThroughputStream> Close()
    {
        lock (_lock)
        {
            _closed = true;
            return [.. _streams.Values];
        }
    }

    /// <summary>
    /// G1: the buffers only on the expert override, before this side writes a byte. A socket the initiator already reset
    /// is refused here, so a stream is never kept that the data port then disposes.
    /// </summary>
    private bool TryApplyWindowOverride(Socket socket)
    {
        if (_windowOverrideBytes is not { } window)
        {
            return true;
        }

        try
        {
            socket.SendBufferSize = window;
            socket.ReceiveBufferSize = window;
            return true;
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
        {
            return false;
        }
    }
}
