using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Domain.Tests.Specs;

public class TestSpecTests
{
    public static TheoryData<TestSpec, string> EveryKind => new()
    {
        { UdpEchoSpec.Default(TimeSpan.FromSeconds(30)), "udpEcho" },
        { TcpConnectSpec.Default(NetworkTesterDefaults.DefaultInitialRto), "tcpConnect" },
        { new TcpThroughputSpec(TestDirection.ResponderToInitiator, 400, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(2), 4, 131_072, 65_536), "tcpThroughput" },
        { PathMtuSpec.Default(TestDirection.InitiatorToResponder, IpVersion.IPv6, TimeSpan.FromMilliseconds(150)), "pathMtu" },
    };

    [Fact]
    public void Attributes_DiscriminatorsAreProtocolNames()
    {
        typeof(TestSpec).GetCustomAttribute<JsonPolymorphicAttribute>()!.TypeDiscriminatorPropertyName.Should().Be("$kind");

        typeof(TestSpec).GetCustomAttributes<JsonDerivedTypeAttribute>()
            .ToDictionary(attribute => attribute.DerivedType, attribute => (string)attribute.TypeDiscriminator!)
            .Should().BeEquivalentTo(new Dictionary<Type, string>
            {
                [typeof(UdpEchoSpec)] = "udpEcho",
                [typeof(TcpConnectSpec)] = "tcpConnect",
                [typeof(TcpThroughputSpec)] = "tcpThroughput",
                [typeof(PathMtuSpec)] = "pathMtu",
            });
    }

    [Theory]
    [MemberData(nameof(EveryKind))]
    public void SerializeDeserialize_RoundTripsEveryKind(TestSpec spec, string discriminator)
    {
        var json = JsonSerializer.Serialize(spec);

        using (var document = JsonDocument.Parse(json))
        {
            var properties = document.RootElement.EnumerateObject().Select(property => property.Name).ToList();
            properties[0].Should().Be("$kind");
            document.RootElement.GetProperty("$kind").GetString().Should().Be(discriminator);
            properties.Should().NotContain(name => name.Equals("Kind", StringComparison.OrdinalIgnoreCase));
        }

        JsonSerializer.Deserialize<TestSpec>(json).Should().Be(spec);
    }

    [Fact]
    public void Kind_MatchesEachSpec()
    {
        UdpEchoSpec.Default(TimeSpan.FromSeconds(1)).Kind.Should().Be(TestKind.UdpEcho);
        TcpConnectSpec.Default(TimeSpan.FromSeconds(1)).Kind.Should().Be(TestKind.TcpConnect);
        PathMtuSpec.Default(TestDirection.InitiatorToResponder, IpVersion.IPv4, null).Kind.Should().Be(TestKind.PathMtu);
    }

    [Fact]
    public void IpVersion_WireNamesAreLowerCase()
    {
        typeof(IpVersion).GetField(nameof(IpVersion.IPv4))!.GetCustomAttribute<JsonStringEnumMemberNameAttribute>()!.Name.Should().Be("ipv4");
        typeof(IpVersion).GetField(nameof(IpVersion.IPv6))!.GetCustomAttribute<JsonStringEnumMemberNameAttribute>()!.Name.Should().Be("ipv6");
    }

    [Fact]
    public void Defaults_MatchFeatureValues()
    {
        TcpConnectSpec.Default(TimeSpan.FromSeconds(3)).Should().Be(new TcpConnectSpec(10, TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(10)));
        UdpEchoSpec.Default(TimeSpan.FromSeconds(30)).Should().Be(
            new UdpEchoSpec(50, 72, 1300, 10, TimeSpan.FromSeconds(30), 5, TimeSpan.FromSeconds(3), ProbeSchedule.Fixed, 0, false));
        PathMtuSpec.Default(TestDirection.InitiatorToResponder, IpVersion.IPv4, null).Should().Be(
            new PathMtuSpec(TestDirection.InitiatorToResponder, IpVersion.IPv4, 548, 1472, 3, TimeSpan.FromMilliseconds(300)));
        PathMtuSpec.Default(TestDirection.InitiatorToResponder, IpVersion.IPv6, TimeSpan.FromMilliseconds(150)).Should().Be(
            new PathMtuSpec(TestDirection.InitiatorToResponder, IpVersion.IPv6, 1232, 1452, 3, TimeSpan.FromMilliseconds(450)));
    }
}
