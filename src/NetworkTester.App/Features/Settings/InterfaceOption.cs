namespace NetworkTester.App.Features.Settings;

/// <summary>One entry of "Answer on interface": "Ethernet · 10.1.2.3", or every interface (<see cref="Address"/> null).</summary>
public sealed record InterfaceOption(string? Address, string Text);
