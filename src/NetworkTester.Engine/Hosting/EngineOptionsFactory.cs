using Microsoft.Extensions.Options;

namespace NetworkTester.Engine.Hosting;

/// <summary>
/// Builds <see cref="EngineOptions"/> from <see cref="EngineSettingsCache"/>: the record is init-only, so it is made
/// whole here instead of mutated by an <c>IConfigureOptions</c> (PRP 08 Deviations).
/// </summary>
internal sealed class EngineOptionsFactory(EngineSettingsCache cache) : IOptionsFactory<EngineOptions>
{
    public EngineOptions Create(string name) => cache.Current;
}
