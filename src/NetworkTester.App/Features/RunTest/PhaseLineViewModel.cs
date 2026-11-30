namespace NetworkTester.App.Features.RunTest;

/// <summary>One "What will run" row: "1", <c>PhasePlan.DisplayName</c>, <c>PhasePlan.Detail</c> (ProfilePlanner, PRP 02).</summary>
public sealed record PhaseLineViewModel(string Number, string Name, string Detail);
