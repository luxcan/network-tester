using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;

namespace NetworkTester.Domain.Tests.Runs;

public class PhaseProgressTests
{
    [Fact]
    public void FromPlan_UsesShortNames_AllWaiting()
    {
        var link = new LinkSettings(DeviceId.New(), 800, true, true, false, false, null);
        var request = new RunRequest(link.PeerId, ProfileKind.CommissionLink, null, null, null, new ReportedUser("a.lee", "HQ"));
        var plan = ProfilePlanner.Plan(request, "HQ", "Branch-02", link);

        var phases = PhaseProgress.FromPlan(plan);

        phases.Select(phase => phase.DisplayName).Should().Equal(
            "Connecting", "Connect time", "Latency", "Find MTU", "HQ → Branch-02", "Branch-02 → HQ", "Latency after load", "Saving");
        phases.Should().OnlyContain(phase => phase.State == PhaseState.Waiting && phase.ValueText.Length == 0);
        phases.Select(phase => phase.Kind).Should().Equal(plan.Phases.Select(phase => phase.Kind));
    }
}
