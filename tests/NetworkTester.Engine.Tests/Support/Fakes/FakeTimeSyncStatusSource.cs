using NetworkTester.Domain.Clock;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>A settable <see cref="ITimeSyncStatusSource"/>; by default Windows syncs with time.example.lan and just did.</summary>
internal sealed class FakeTimeSyncStatusSource(TimeProvider time) : ITimeSyncStatusSource
{
    public string? Server { get; set; } = "time.example.lan";

    public Func<WindowsTimeStatus>? Status { get; set; }

    public WindowsTimeStatus Read() => Status?.Invoke() ?? new WindowsTimeStatus(true, Server, time.GetUtcNow(), true, null);

    public string? ConfiguredTimeServer() => Server;
}
