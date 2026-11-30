namespace NetworkTester.Domain.Tests;

public class AssemblyMarkerTests
{
    [Fact]
    public void AssemblyMarker_LivesInDomainRootNamespace()
    {
        typeof(AssemblyMarker).Namespace.Should().Be("NetworkTester.Domain");
    }
}
