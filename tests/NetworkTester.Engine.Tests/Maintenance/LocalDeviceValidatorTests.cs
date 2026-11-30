using System.Net;
using NetworkTester.Domain.Profiles;
using NetworkTester.Engine.Maintenance;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Tests.Maintenance;

public sealed class LocalDeviceValidatorTests
{
    private static readonly IReadOnlyList<LocalAddress> s_interfaces = [new("Ethernet", IPAddress.Parse("10.1.2.3"))];

    internal static LocalDeviceEdit Valid { get; } = new(
        "HQ", "hq.example.lan", null, "47200", "47201", string.Empty, "1", DurationUnit.Hours, "4", "6", string.Empty);

    public static TheoryData<string, string, string> Rules() => new()
    {
        { nameof(LocalDeviceEdit.DeviceName), "   ", "Enter a name of 1 to 63 characters." },
        { nameof(LocalDeviceEdit.DeviceName), new string('a', 64), "Enter a name of 1 to 63 characters." },
        { nameof(LocalDeviceEdit.DeviceName), "HQ\tPC", "Enter a name of 1 to 63 characters." },
        { nameof(LocalDeviceEdit.AdvertisedAddress), "https://hq.example.lan", "Enter a name such as hq.example.lan or an IPv4 address." },
        { nameof(LocalDeviceEdit.AdvertisedAddress), "hq.example.lan:47200", "Enter a name such as hq.example.lan or an IPv4 address." },
        { nameof(LocalDeviceEdit.AdvertisedAddress), "10.1.2", "Enter a name such as hq.example.lan or an IPv4 address." },
        { nameof(LocalDeviceEdit.AdvertisedAddress), "-hq.example.lan", "Enter a name such as hq.example.lan or an IPv4 address." },
        { nameof(LocalDeviceEdit.InterfaceAddress), "10.9.9.9", "10.9.9.9 is no longer on this PC. Choose another interface." },
        { nameof(LocalDeviceEdit.ControlPortText), "80", "Enter a port from 1024 to 65535." },
        { nameof(LocalDeviceEdit.ControlPortText), "65536", "Enter a port from 1024 to 65535." },
        { nameof(LocalDeviceEdit.DataPortText), "abc", "Enter a port from 1024 to 65535." },
        { nameof(LocalDeviceEdit.DataPortText), "47200", "The data port must differ from the control port." },
        { nameof(LocalDeviceEdit.MaxThroughputText), "0", "Enter 1 to 10,000 Mbit/s, or leave it blank to follow each link's speed." },
        { nameof(LocalDeviceEdit.MaxThroughputText), "10001", "Enter 1 to 10,000 Mbit/s, or leave it blank to follow each link's speed." },
        { nameof(LocalDeviceEdit.MaxDurationValueText), "2", "Enter 5 seconds to 1 hour." },
        { nameof(LocalDeviceEdit.MaxStreamsText), "17", "Enter 1 to 16 streams." },
        { nameof(LocalDeviceEdit.MaxStreamsText), "0", "Enter 1 to 16 streams." },
        { nameof(LocalDeviceEdit.HeavyTestsPerHourText), "7", "Enter 0 to 6. 0 refuses every heavy test." },
        { nameof(LocalDeviceEdit.HeavyTestsPerHourText), "-1", "Enter 0 to 6. 0 refuses every heavy test." },
        { nameof(LocalDeviceEdit.TimeServerOverrideText), "time example", "Enter a time server name or address, or leave it blank to use Windows' server." },
    };

    [Theory]
    [MemberData(nameof(Rules))]
    public void LocalDeviceValidator_EveryFieldRule_ReturnsExactMessage(string field, string value, string message)
    {
        var edit = With(field, value);

        var errors = LocalDeviceValidator.Validate(edit, s_interfaces);

        errors.Should().ContainSingle().Which.Should().Be(new Domain.Validation.ValidationMessage(field, message));
    }

    [Theory]
    [InlineData("10.1.2.3")]
    [InlineData("hq.example.lan")]
    [InlineData("HQ-PC01")]
    [InlineData("")]
    public void LocalDeviceValidator_AddressOrBlank_Valid(string address)
    {
        LocalDeviceValidator.Validate(Valid with { AdvertisedAddress = address }, s_interfaces).Should().BeEmpty();
    }

    [Fact]
    public void LocalDeviceValidator_ValidEdit_NoMessages()
    {
        LocalDeviceValidator.Validate(Valid with { InterfaceAddress = "10.1.2.3", MaxThroughputText = "1,000", TimeServerOverrideText = "time.example.lan" }, s_interfaces)
            .Should().BeEmpty();
    }

    [Fact]
    public void LocalDeviceValidator_PortMessages_NameTheTypedPortAndTheSuggestion()
    {
        LocalDeviceValidator.InUseMessage(47200, 47202).Should().Be("Port 47200 is in use by another program. 47202 is free.");
        LocalDeviceValidator.ReservedMessage(47200, 50000).Should().Be("Port 47200 is reserved by Windows (excluded range). 50000 is free.");
        LocalDeviceValidator.InUseMessage(47200, null).Should().Be("Port 47200 is in use by another program.");
        LocalDeviceValidator.FqdnHint("hq-pc01.example.lan")
            .Should().Be("An FQDN such as hq-pc01.example.lan keeps working when this PC's IP address changes.");
    }

    [Theory]
    [InlineData(3600, "1", DurationUnit.Hours)]
    [InlineData(1800, "30", DurationUnit.Minutes)]
    [InlineData(45, "45", DurationUnit.Seconds)]
    public void LocalDeviceValidator_DurationText_UsesTheLargestWholeUnit(int seconds, string value, DurationUnit unit)
    {
        LocalDeviceValidator.DurationText(TimeSpan.FromSeconds(seconds)).Should().Be((value, unit));
    }

    private static LocalDeviceEdit With(string field, string value) => field switch
    {
        nameof(LocalDeviceEdit.DeviceName) => Valid with { DeviceName = value },
        nameof(LocalDeviceEdit.AdvertisedAddress) => Valid with { AdvertisedAddress = value },
        nameof(LocalDeviceEdit.InterfaceAddress) => Valid with { InterfaceAddress = value },
        nameof(LocalDeviceEdit.ControlPortText) => Valid with { ControlPortText = value },
        nameof(LocalDeviceEdit.DataPortText) => Valid with { DataPortText = value },
        nameof(LocalDeviceEdit.MaxThroughputText) => Valid with { MaxThroughputText = value },
        nameof(LocalDeviceEdit.MaxDurationValueText) => Valid with { MaxDurationValueText = value, MaxDurationUnit = DurationUnit.Seconds },
        nameof(LocalDeviceEdit.MaxStreamsText) => Valid with { MaxStreamsText = value },
        nameof(LocalDeviceEdit.HeavyTestsPerHourText) => Valid with { HeavyTestsPerHourText = value },
        nameof(LocalDeviceEdit.TimeServerOverrideText) => Valid with { TimeServerOverrideText = value },
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Unknown field."),
    };
}
