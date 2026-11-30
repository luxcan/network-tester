namespace NetworkTester.App.Infrastructure;

/// <summary>What <see cref="SingleInstanceGuard"/> found when it was created (ui-conventions U-2 step 1).</summary>
internal enum SingleInstanceState
{
    /// <summary>This process is the one copy on the PC.</summary>
    Acquired,

    /// <summary>Another copy runs for this Windows user: bring it forward and exit.</summary>
    RunningHere,

    /// <summary>Another Windows user runs a copy on this PC (fast user switching, RDP): say so and exit (PRP 15 G5).</summary>
    RunningForAnotherUser,
}
