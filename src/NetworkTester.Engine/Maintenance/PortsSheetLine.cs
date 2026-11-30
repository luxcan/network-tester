namespace NetworkTester.Engine.Maintenance;

/// <summary>One row of the ports sheet: "Inbound TCP" · "47200" · "control channel (TLS)"; <see cref="Detail"/> may be empty.</summary>
public sealed record PortsSheetLine(string Label, string Value, string Detail);
