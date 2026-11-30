using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Engine.Sessions;

/// <summary>A responder session started or ended (PRP 14: pause monitoring, mark under load on this pair).</summary>
public sealed class ResponderSessionEventArgs(DeviceId peer, RunId runId, ProfileKind profile, TestKind kind, bool isHeavy) : EventArgs
{
    public DeviceId Peer { get; } = peer;

    public RunId RunId { get; } = runId;

    public ProfileKind Profile { get; } = profile;

    public TestKind Kind { get; } = kind;

    public bool IsHeavy { get; } = isHeavy;
}
