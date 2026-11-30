using System.Net;
using NetworkTester.Domain;
using NetworkTester.Engine.Pairing;
using NetworkTester.Engine.Tests.Support.Control;
using NetworkTester.Tests.Shared;
using Xunit.Abstractions;

namespace NetworkTester.Engine.Tests.Pairing;

/// <summary>
/// PRP 07 § 6 Level 3, two real PCs on a LAN (never automated, PRP 22 T-4). On the Show-a-code PC set
/// <c>NETWORKTESTER_SMOKE_ADVERTISE</c> to its address and run <see cref="PairingSmoke_ShowACode_WaitsForThePeer"/>
/// with the Skip removed; it prints the code. On the other PC set <c>NETWORKTESTER_SMOKE_PEER</c> (address) and
/// <c>NETWORKTESTER_SMOKE_CODE</c> and run <see cref="PairingSmoke_EnterACode_PairsAcrossTheLan"/>. Both data folders
/// must then hold only <c>identity.key</c> (no database below PRP 08).
/// </summary>
[Trait("Category", "Manual")]
public sealed class PairingSmokeTests(ITestOutputHelper output)
{
    private const string Skip = "manual: two PCs on a LAN (PRP 07 § 6 Level 3)";

    [Fact(Skip = Skip)]
    public async Task PairingSmoke_ShowACode_WaitsForThePeer()
    {
        var advertise = Environment.GetEnvironmentVariable("NETWORKTESTER_SMOKE_ADVERTISE") ?? throw new InvalidOperationException("Set NETWORKTESTER_SMOKE_ADVERTISE.");
        await using var device = await TestDevice.StartAsync(
            "HQ",
            TestTimes.NewFakeTime(),
            new TestDeviceOptions { AdvertisedAddress = advertise, ListenOn = new IPEndPoint(IPAddress.Any, NetworkTesterDefaults.ControlPort) });
        var code = await device.Pairing.OpenWindowAsync(CancellationToken.None);
        output.WriteLine($"Code {code.DisplayText} at {code.AddressText}");

        var paired = await AsyncAssert.CompletesAsync(device.WaitForWindowAsync(w => w is PairingWindowState.Paired), TimeSpan.FromMinutes(10));

        output.WriteLine(paired.ToString());
        device.Sandbox.AllFiles().Should().Equal(Path.Combine("data", "identity.key"));
    }

    [Fact(Skip = Skip)]
    public async Task PairingSmoke_EnterACode_PairsAcrossTheLan()
    {
        var peer = Environment.GetEnvironmentVariable("NETWORKTESTER_SMOKE_PEER") ?? throw new InvalidOperationException("Set NETWORKTESTER_SMOKE_PEER.");
        var code = Environment.GetEnvironmentVariable("NETWORKTESTER_SMOKE_CODE") ?? throw new InvalidOperationException("Set NETWORKTESTER_SMOKE_CODE.");
        await using var device = await TestDevice.StartAsync(
            "Branch-02",
            TestTimes.NewFakeTime(),
            new TestDeviceOptions { AdvertisedAddress = Environment.GetEnvironmentVariable("NETWORKTESTER_SMOKE_ADVERTISE") ?? string.Empty, ListenOn = new IPEndPoint(IPAddress.Any, NetworkTesterDefaults.ControlPort) });

        var outcome = await AsyncAssert.CompletesAsync(device.Pairing.PairAsync(peer, code, CancellationToken.None), TimeSpan.FromSeconds(30));

        output.WriteLine(outcome.ToString());
        outcome.Should().BeOfType<PairingOutcome.Succeeded>();
        device.Sandbox.AllFiles().Should().Equal(Path.Combine("data", "identity.key"));
    }
}
