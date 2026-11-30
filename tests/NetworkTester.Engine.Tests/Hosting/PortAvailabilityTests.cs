using System.Net;
using System.Net.Sockets;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Tests.Support.Net;

namespace NetworkTester.Engine.Tests.Hosting;

public sealed class PortAvailabilityTests
{
    private readonly FakeLocalSystemInfo _system = new();

    [Fact]
    public void PortAvailability_PortHeldByOtherSocket_ReturnsPortInUseAndSuggestsNextFree()
    {
        using var held = PortReservation.ReserveStaticTcp();
        var port = held.Port;
        var ports = new PortAvailability(_system);

        var check = ports.Check(IPAddress.Loopback, port, alsoUdp: true);
        var suggested = ports.SuggestFree(IPAddress.Loopback, port, alsoUdp: true, new HashSet<int>());

        check.Should().Be(PortCheck.PortInUse);
        suggested.Should().NotBeNull().And.BeGreaterThan(port, "the walk goes upward from the failed port (G3)");
        using var tcp = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { ExclusiveAddressUse = true };
        using var udp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { ExclusiveAddressUse = true };
        tcp.Bind(new IPEndPoint(IPAddress.Loopback, suggested!.Value));
        udp.Bind(new IPEndPoint(IPAddress.Loopback, suggested.Value));
    }

    [Fact]
    public void PortAvailability_AccessDeniedInsideExcludedRange_ReturnsExcludedRange()
    {
        _system.Excluded.Add(new PortRange(47200, 47299, IsUdp: false));
        var ports = new PortAvailability(_system, (_, _) => SocketError.AccessDenied);

        ports.Check(IPAddress.Any, 47250, alsoUdp: false).Should().Be(PortCheck.ExcludedRange);
        ports.Check(IPAddress.Any, 47400, alsoUdp: false).Should().Be(PortCheck.PortInUse, "10013 outside a range is another program's exclusive use (G1)");
        ports.Classify(SocketError.AddressNotAvailable, 47200, udp: false).Should().Be(PortCheck.AddressUnavailable);
        ports.Classify(SocketError.AddressAlreadyInUse, 47200, udp: false).Should().Be(PortCheck.PortInUse);
    }

    [Fact]
    public void PortAvailability_Suggestion_SkipsEveryExcludedRange()
    {
        _system.Excluded.Add(new PortRange(47200, 47299, IsUdp: false));
        _system.Excluded.Add(new PortRange(47300, 47350, IsUdp: true));
        var tried = new List<int>();
        var ports = new PortAvailability(_system, (endpoint, _) =>
        {
            tried.Add(endpoint.Port);
            return null;
        });

        var suggested = ports.SuggestFree(IPAddress.Any, 47200, alsoUdp: true, new HashSet<int>());

        suggested.Should().Be(47351);
        tried.Should().OnlyContain(p => p == 47351, "no port inside an excluded range is even tried");
    }

    [Fact]
    public void PortAvailability_EveryCandidateExcluded_ReturnsNullInsteadOfLooping()
    {
        _system.Excluded.Add(new PortRange(49_152, 65_535, IsUdp: false));
        var tried = new List<int>();
        var ports = new PortAvailability(_system, (endpoint, _) =>
        {
            tried.Add(endpoint.Port);
            return null;
        });

        var suggested = ports.SuggestFree(IPAddress.Any, 50_000, alsoUdp: false, new HashSet<int>());

        suggested.Should().BeNull("the whole dynamic range is excluded, so there is nothing to suggest");
        tried.Should().BeEmpty();
    }

    [Fact]
    public void PortAvailability_SuggestionAtTheTop_WrapsToTheDynamicRange()
    {
        var ports = new PortAvailability(_system, (endpoint, _) => endpoint.Port == 65_535 ? SocketError.AddressAlreadyInUse : null);

        ports.SuggestFree(IPAddress.Any, 65_534, alsoUdp: false, new HashSet<int>()).Should().Be(49_152);
    }
}
