using NetworkTester.Domain.Runs;

namespace NetworkTester.Protocol.Tests.Support;

/// <summary>The fixed inputs of every golden frame and probe (protocol.md P-14, PRP 06 § 6). Never random.</summary>
internal static class GoldenValues
{
    public const string AppVersion = "1.0.0";
    public const string OsBuild = "10.0.26100";
    public const string LocalName = "HQ";
    public const string PeerName = "Branch-02";
    public const string ThirdName = "DR-Site";
    public const string LocalHostname = "HQ-PC";
    public const string PeerHostname = "BRANCH02-PC";
    public const string UserName = "a.lee";
    public const string OtherUserName = "r.singh";
    public const string LocalAddress = "hq.example.lan";
    public const string PeerAddress = "10.20.0.5";
    public const string PeerFqdn = "branch02.example.lan";
    public const string NatAddress = "203.0.113.7";
    public const int ControlPort = 47_200;
    public const int DataPort = 47_201;
    public const long StopwatchFrequency = 10_000_000;
    public const int UtcOffsetMinutes = 480;
    public const byte Padding = 0xA5;

    public static Guid LocalDeviceId { get; } = new("11111111-1111-1111-1111-111111111111");

    public static Guid PeerDeviceId { get; } = new("22222222-2222-2222-2222-222222222222");

    public static RunId TestRunId { get; } = new(new Guid("0F8FAD5B-D9CB-469F-A165-70867728950E"));

    public static DateTimeOffset Time { get; } = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    public static byte[] LocalNonce => Filled(16, 0x11);

    public static byte[] PeerNonce => Filled(16, 0x22);

    public static byte[] TokenBytes => Filled(16, 0x33);

    /// <summary>00 01 … 1F.</summary>
    public static byte[] MacKey => [.. Enumerable.Range(0, 32).Select(i => (byte)i)];

    public static byte[] CPacePoint => Filled(32, 0x44);

    public static byte[] CPaceTag => Filled(64, 0x44);

    public static byte[] Certificate => Filled(64, 0x55);

    public static byte[] Filled(int length, byte value) => [.. Enumerable.Repeat(value, length)];
}
