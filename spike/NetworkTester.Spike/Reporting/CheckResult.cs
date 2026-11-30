namespace NetworkTester.Spike.Reporting;

/// <summary>One built-in self-check of a proof (PRP 01 §6 Level 2): printed as PASS/FAIL with its numbers.</summary>
internal sealed record CheckResult(string Name, bool Passed, string Detail);
