using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Protocol.Messages;

/// <summary>
/// One test of a run, or a dry-run grant when <see cref="Preflight"/> (protocol.md P-4.1). Read
/// <c>spec.$kind</c> with <see cref="Serialization.MessageSerializer.TryReadSpecKind"/> before unwrapping.
/// </summary>
public sealed record TestRequestBody(
    PhaseKind Phase,
    TestSpec Spec,
    ProfileKind Profile,
    RequestedByDto RequestedBy,
    bool Preflight,
    DateTimeOffset RunStartedUtc);
