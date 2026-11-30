using System.Net;

namespace NetworkTester.Engine.Platform;

/// <summary>Whether Windows says the route to a peer is metered (FEATURES 2.1: "Metered link" is pre-ticked from it).</summary>
public interface INetworkCostInfo
{
    /// <summary>False when Windows says unrestricted, or cannot say: monitoring is never blocked on it (PRP 14 G11).</summary>
    bool IsMetered(IPAddress peer);
}
