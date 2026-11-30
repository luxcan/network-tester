using Microsoft.Extensions.Time.Testing;

namespace NetworkTester.Tests.Shared;

/// <summary>Fixed instants for every test (PRP 22 T-5, G2). Never the FakeTimeProvider default of 2000-01-01.</summary>
internal static class TestTimes
{
    public static DateTimeOffset Start { get; } = new(2026, 1, 15, 9, 12, 0, TimeSpan.Zero);

    public static FakeTimeProvider NewFakeTime() => new(Start);
}
