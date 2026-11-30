namespace NetworkTester.Engine.Maintenance;

/// <summary>
/// "Ports to open (for IT)" (PRP 20 § 5): the heading ("Network Tester on HQ (hq.example.lan)"), the label / value rows,
/// and <see cref="Text"/>, the same content as plain lines for Copy. Read-only: no rule is ever made from it.
/// </summary>
public sealed record PortsSheet(string Heading, IReadOnlyList<PortsSheetLine> Lines, string Text);
