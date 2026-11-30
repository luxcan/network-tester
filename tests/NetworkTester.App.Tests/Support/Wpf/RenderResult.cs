namespace NetworkTester.App.Tests.Support.Wpf;

/// <summary>What an off-screen render found: names outside the host (or not visible) and names not found at all.</summary>
internal sealed record RenderResult(int Width, int Height, IReadOnlyList<string> OutOfBounds, IReadOnlyList<string> Missing, string? SavedPngPath);
