namespace NetworkTester.Engine.Hosting;

/// <summary>The only <see cref="IAppPaths"/>: every path is under the folder it is given (contracts.md § 2).</summary>
public sealed class AppPaths : IAppPaths
{
    private const string DataFolderName = "data";
    private const string DatabaseFileName = "networktester.db";
    private const string IdentityKeyFileName = "identity.key";
    private const string StartupErrorFileName = "startup-error.txt";
    private const string ExecutableFileName = "NetworkTester.exe";

    /// <summary>Throws <see cref="ArgumentException"/> when <paramref name="appDirectory"/> is blank or relative.</summary>
    public AppPaths(string appDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appDirectory);
        if (!Path.IsPathFullyQualified(appDirectory))
        {
            throw new ArgumentException("The app folder must be a full path.", nameof(appDirectory));
        }

        AppDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(appDirectory));
        DataDirectory = Path.Combine(AppDirectory, DataFolderName);
        DatabasePath = Path.Combine(DataDirectory, DatabaseFileName);
        IdentityKeyPath = Path.Combine(DataDirectory, IdentityKeyFileName);
        StartupErrorPath = Path.Combine(DataDirectory, StartupErrorFileName);
        ExecutablePath = Environment.ProcessPath ?? Path.Combine(AppDirectory, ExecutableFileName);
    }

    public string AppDirectory { get; }

    public string DataDirectory { get; }

    public string DatabasePath { get; }

    public string IdentityKeyPath { get; }

    public string StartupErrorPath { get; }

    public string ExecutablePath { get; }

    /// <summary>The paths of the running exe's folder.</summary>
    public static AppPaths FromBaseDirectory() => new(AppContext.BaseDirectory);

    public void EnsureDataDirectory() => Directory.CreateDirectory(DataDirectory);
}
