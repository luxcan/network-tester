namespace NetworkTester.Tests.Shared;

/// <summary>Finds the folder holding NetworkTester.sln by walking up from the test binaries. PRP 22 links it into every test project.</summary>
internal static class RepositoryRootLocator
{
    public static string Path { get; } = Find();

    private static string Find()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(System.IO.Path.Combine(dir.FullName, "NetworkTester.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("NetworkTester.sln not found above " + AppContext.BaseDirectory);
    }
}
