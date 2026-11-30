using System.Diagnostics.CodeAnalysis;

namespace NetworkTester.App.Tests.Support.Wpf;

/// <summary>Every test class that touches WPF joins this collection: they run one at a time on <see cref="WpfThread"/>.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "xUnit collection definition; the name is the PRP 22 contract.")]
public sealed class WpfCollection
{
    public const string Name = "Wpf";
}
