using System.Net;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Engine.Sessions;

/// <summary>What <see cref="SessionTable"/> needs to arm a session, besides the fresh token and key.</summary>
internal sealed record ArmedSessionRequest(
    RunId RunId,
    DeviceId Peer,
    string PeerName,
    ProfileKind Profile,
    TestSpec Granted,
    IPAddress Source,
    bool IsHeavy,
    DateTimeOffset ExpiresUtc);
