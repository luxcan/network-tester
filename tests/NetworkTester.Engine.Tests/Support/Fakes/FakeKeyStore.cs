using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>An in-memory <see cref="IKeyStore"/>: <see cref="NextLoad"/> scripts what the next load returns.</summary>
internal sealed class FakeKeyStore : IKeyStore
{
    private byte[]? _saved;

    /// <summary>When set, the next <see cref="TryLoad"/> returns it (once); otherwise the last saved blob or Missing.</summary>
    public KeyLoadResult? NextLoad { get; set; }

    public int SaveCount { get; private set; }

    public string? SavedPath { get; private set; }

    public KeyLoadResult TryLoad(string path)
    {
        if (NextLoad is { } scripted)
        {
            NextLoad = null;
            return scripted;
        }

        return _saved is null ? new KeyLoadResult.Missing() : new KeyLoadResult.Loaded((byte[])_saved.Clone());
    }

    public void Save(string path, ReadOnlySpan<byte> plaintextBlob)
    {
        _saved = plaintextBlob.ToArray();
        SavedPath = path;
        SaveCount++;
    }
}
