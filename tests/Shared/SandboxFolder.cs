namespace NetworkTester.Tests.Shared;

/// <summary>
/// A throwaway "app folder" under the test binaries: <c>bin/.../sandbox/&lt;guid&gt;/app/</c>, never %TEMP% (PRP 22 T-6).
/// Owners of open handles (SQLite pools, streams) register a cleanup that runs before the folder is deleted (G13).
/// </summary>
internal sealed class SandboxFolder : IDisposable
{
    private const int DeleteAttempts = 5;
    private static readonly TimeSpan s_deleteRetryDelay = TimeSpan.FromMilliseconds(100);

    private readonly List<Action> _cleanups = [];
    private bool _disposed;

    public SandboxFolder()
    {
        Root = Path.Combine(AppContext.BaseDirectory, "sandbox", Guid.NewGuid().ToString("N"));
        AppDirectory = Path.Combine(Root, "app");
        Directory.CreateDirectory(AppDirectory);
    }

    public string Root { get; }

    public string AppDirectory { get; }

    public void RegisterCleanup(Action cleanup)
    {
        ArgumentNullException.ThrowIfNull(cleanup);
        ObjectDisposedException.ThrowIf(_disposed, this);
        _cleanups.Add(cleanup);
    }

    public IReadOnlyList<string> FilesOutsideAppDirectory()
    {
        var inside = AppDirectory + Path.DirectorySeparatorChar;
        return [.. EnumerateFiles(Root)
            .Where(path => !path.StartsWith(inside, StringComparison.OrdinalIgnoreCase))
            .Select(path => Path.GetRelativePath(Root, path))];
    }

    public IReadOnlyList<string> AllFiles() =>
        [.. EnumerateFiles(AppDirectory).Select(path => Path.GetRelativePath(AppDirectory, path))];

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        var failures = new List<Exception>();
        foreach (var cleanup in _cleanups)
        {
            try
            {
                cleanup();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                failures.Add(ex);
            }
        }

        try
        {
            DeleteWithRetry();
        }
        catch (IOException ex)
        {
            failures.Add(ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            failures.Add(ex);
        }

        if (failures.Count > 0)
        {
            throw new AggregateException("Sandbox cleanup failed for " + Root, failures);
        }
    }

    private static IEnumerable<string> EnumerateFiles(string folder) =>
        Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase)
            : [];

    private void DeleteWithRetry()
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (Directory.Exists(Root))
                {
                    Directory.Delete(Root, recursive: true);
                }

                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == DeleteAttempts)
                {
                    throw new IOException($"Sandbox folder still in use after {DeleteAttempts} attempts: {Root}", ex);
                }

                Task.Delay(s_deleteRetryDelay).GetAwaiter().GetResult();
            }
        }
    }
}
