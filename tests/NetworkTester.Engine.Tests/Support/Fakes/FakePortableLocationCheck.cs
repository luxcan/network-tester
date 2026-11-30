using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>Answers a fixed <see cref="Result"/> and records every folder it was asked about (PRP 22 T-9).</summary>
internal sealed class FakePortableLocationCheck : IPortableLocationCheck
{
    public LocationCheckResult Result { get; set; } = LocationCheckResult.Ok;

    public List<string> Checked { get; } = [];

    public LocationCheckResult Check(string appDirectory)
    {
        Checked.Add(appDirectory);
        return Result;
    }
}
