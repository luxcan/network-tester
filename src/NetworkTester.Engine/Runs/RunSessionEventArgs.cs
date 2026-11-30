using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;

namespace NetworkTester.Engine.Runs;

/// <summary>A run this device initiated started or ended.</summary>
public sealed class RunSessionEventArgs(IRunSession session, DeviceId peer, ProfileKind profile, bool isHeavy) : EventArgs
{
    public IRunSession Session { get; } = session;

    public DeviceId Peer { get; } = peer;

    public ProfileKind Profile { get; } = profile;

    public bool IsHeavy { get; } = isHeavy;
}
