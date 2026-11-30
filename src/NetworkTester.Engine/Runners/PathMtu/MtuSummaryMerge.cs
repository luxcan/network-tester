using NetworkTester.Domain.Mtu;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Engine.Runners.PathMtu;

/// <summary>
/// Find MTU runs its two directions as two tests (PRP 02: one <c>PathMtuSpec</c> each, in list order); each one's
/// <see cref="MtuAnalyzer"/> result fills only its own direction's half of the run's <see cref="MtuSummary"/>. No maths here.
/// </summary>
internal static class MtuSummaryMerge
{
    public static MtuSummary Combine(MtuSummary? earlier, MtuSummary part, TestDirection direction)
    {
        ArgumentNullException.ThrowIfNull(part);
        if (earlier is null)
        {
            return part;
        }

        return direction == TestDirection.InitiatorToResponder
            ? earlier with
            {
                Family = part.Family,
                ForwardPathMtu = part.ForwardPathMtu,
                ForwardLargestPayload = part.ForwardLargestPayload,
                LocalPmtuCacheBytes = part.LocalPmtuCacheBytes,
                FragmentsPass = part.FragmentsPass,
                IcmpReturnedForward = part.IcmpReturnedForward,
            }
            : earlier with
            {
                Family = part.Family,
                ReversePathMtu = part.ReversePathMtu,
                ReverseLargestPayload = part.ReverseLargestPayload,
                IcmpReturnedReverse = part.IcmpReturnedReverse,
            };
    }
}
