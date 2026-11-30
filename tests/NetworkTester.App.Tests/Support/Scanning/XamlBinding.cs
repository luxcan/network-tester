namespace NetworkTester.App.Tests.Support.Scanning;

/// <summary>
/// One binding found in XAML. <see cref="DataContextType"/> is the view-model type in scope (from
/// <c>d:DataContext</c>, a <c>DataTemplate</c>'s <c>DataType</c>, or a bound <c>DataContext</c>), or null when none is declared.
/// </summary>
internal sealed record XamlBinding(string RelativePath, int Line, string Element, string Attribute, string Path,
    Type? DataContextType, XamlBindingKind Kind)
{
    public override string ToString() => $"{RelativePath}:{Line}: <{Element} {Attribute}=\"{{Binding {Path}}}\">";
}
