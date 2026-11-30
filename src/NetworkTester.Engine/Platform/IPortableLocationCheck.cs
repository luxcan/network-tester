namespace NetworkTester.Engine.Platform;

/// <summary>Whether the app may run from a folder: local, writable, not Program Files (CLAUDE.md § Portability).</summary>
public interface IPortableLocationCheck
{
    LocationCheckResult Check(string appDirectory);
}
