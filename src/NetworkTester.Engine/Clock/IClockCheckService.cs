using NetworkTester.Domain.Clock;
using NetworkTester.Domain.Devices;

namespace NetworkTester.Engine.Clock;

/// <summary>
/// This device's clock status (FEATURES 2.3.11, M-19) and the per-peer clock verdicts: checked at start, every 15
/// minutes and on Check now; a wall-clock step turns it Red until a later good check. Both events are raised on an
/// engine thread (PRP 12 G11): view models marshal them to the UI.
/// </summary>
public interface IClockCheckService
{
    ClockStatus Current { get; }

    ClockCheckDetails Details { get; }

    /// <summary>The status kind, reason or bound (to 0.1 ms) changed, a new own check replaced the old one (peers must hear it), or the cross-check outcome changed (a peer's Clock cell).</summary>
    event EventHandler? Changed;

    event EventHandler<TimeStepEventArgs>? TimeStepped;

    /// <summary>Settings "Check now".</summary>
    Task<ClockCheckDetails> CheckNowAsync(CancellationToken ct);

    /// <summary>A run (or monitoring, PRP 14) measured the peer's clock against this one.</summary>
    void ReportPeerEvidence(DeviceId peerId, PeerClockEvidence evidence);

    /// <summary>The peer's own SNTP check as its HelloAck or PeerStatus reported it (null: it has none).</summary>
    void ReportPeerOwnCheck(DeviceId peerId, string peerName, SntpMeasurement? check);

    /// <summary>What the Devices table shows for the peer: its reported status, or Red when this device's evidence blames it.</summary>
    ClockStatus StatusForPeer(DeviceId peerId, ClockStatus reportedByPeer);
}
