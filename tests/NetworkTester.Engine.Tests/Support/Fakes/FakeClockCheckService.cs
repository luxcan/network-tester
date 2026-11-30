using System.Collections.Concurrent;
using NetworkTester.Domain.Clock;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Clock;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>An <see cref="IClockCheckService"/> for unit tests that build an engine type by hand: a settable status, recorded reports.</summary>
internal sealed class FakeClockCheckService : IClockCheckService
{
    private ClockStatus _current = ClockStatus.Unknown;

    public event EventHandler? Changed;

    public event EventHandler<TimeStepEventArgs>? TimeStepped;

    public ClockStatus Current => Volatile.Read(ref _current);

    public ClockCheckDetails Details => ClockCheckDetails.NotChecked with { Status = Current };

    public ConcurrentQueue<(DeviceId Peer, string Name, SntpMeasurement? Check)> OwnChecks { get; } = new();

    public ConcurrentQueue<(DeviceId Peer, PeerClockEvidence Evidence)> Evidence { get; } = new();

    public void Set(ClockStatus status)
    {
        Volatile.Write(ref _current, status);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Step(TimeStep step) => TimeStepped?.Invoke(this, new TimeStepEventArgs(step));

    public Task<ClockCheckDetails> CheckNowAsync(CancellationToken ct) => Task.FromResult(Details);

    public void ReportPeerEvidence(DeviceId peerId, PeerClockEvidence evidence) => Evidence.Enqueue((peerId, evidence));

    public void ReportPeerOwnCheck(DeviceId peerId, string peerName, SntpMeasurement? check) => OwnChecks.Enqueue((peerId, peerName, check));

    public ClockStatus StatusForPeer(DeviceId peerId, ClockStatus reportedByPeer) => reportedByPeer;
}
