using Microsoft.Extensions.Options;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>An <see cref="IOptionsMonitor{TOptions}"/> that always returns one value, for types built outside a container.</summary>
internal sealed class FixedOptionsMonitor<T>(T value) : IOptionsMonitor<T>
{
    public T CurrentValue => value;

    public T Get(string? name) => value;

    public IDisposable? OnChange(Action<T, string?> listener) => null;
}
