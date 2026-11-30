namespace NetworkTester.App.Tests.Support.Scanning;

/// <summary>Only <see cref="DataContextPath"/> bindings are resolved against a view-model type (G11).</summary>
internal enum XamlBindingKind
{
    DataContextPath,
    ElementName,
    RelativeSource,
    Source,
    TemplateBinding,
    NoPath,
}
