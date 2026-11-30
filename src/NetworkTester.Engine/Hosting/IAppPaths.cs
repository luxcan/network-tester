namespace NetworkTester.Engine.Hosting;

/// <summary>
/// Every location the app uses, derived from its own folder (CLAUDE.md § Portability, contracts.md § 2). The only
/// type that composes a path.
/// </summary>
public interface IAppPaths
{
    /// <summary>The app's folder (<see cref="AppContext.BaseDirectory"/>), trailing separator trimmed.</summary>
    string AppDirectory { get; }

    /// <summary><c>AppDirectory\data</c>, the only folder the app writes.</summary>
    string DataDirectory { get; }

    /// <summary><c>DataDirectory\networktester.db</c>.</summary>
    string DatabasePath { get; }

    /// <summary><c>DataDirectory\identity.key</c>.</summary>
    string IdentityKeyPath { get; }

    /// <summary><c>DataDirectory\startup-error.txt</c>.</summary>
    string StartupErrorPath { get; }

    /// <summary><see cref="Environment.ProcessPath"/>, for firewall-rule matching.</summary>
    string ExecutablePath { get; }

    /// <summary>Creates <see cref="DataDirectory"/> when it is missing.</summary>
    void EnsureDataDirectory();
}
