namespace NetworkTester.App.Features.Activity;

/// <summary>One choice of an Activity filter drop-down ("All devices", "Branch-02", "Last 7 days").</summary>
public sealed record FilterOption<T>(string Text, T Value);
