using System.Text.RegularExpressions;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Support.Scanning;

/// <summary>A scanner that finds nothing is never trusted (G10): each one must find a planted sample.</summary>
public sealed class ScannerSelfTests
{
    private const string Header =
        "<UserControl xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"\n"
        + "             xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"\n"
        + "             xmlns:d=\"http://schemas.microsoft.com/expression/blend/2008\"\n"
        + "             xmlns:t=\"clr-namespace:NetworkTester.App.Tests.Support.Scanning;assembly=NetworkTester.App.Tests\"\n"
        + "             d:DataContext=\"{d:DesignInstance Type=t:ScannerSampleModel}\">\n";

    private const string Footer = "</UserControl>";

    private static readonly Regex s_banned = new(@"\bTask\s*\.\s*Delay\b|\bThread\s*\.\s*Sleep\b", RegexOptions.CultureInvariant);

    [Fact]
    public void SourceScanner_FindsBannedCall_InSampleSource()
    {
        const string sample = "namespace N;\r\n\r\nclass C\r\n{\r\n    async Task M() => await Task.Delay(5);\r\n}\r\n";

        var found = SourceScanner.FindInText("C.cs", sample, s_banned);

        found.Should().ContainSingle();
        found[0].Line.Should().Be(5);
        found[0].Text.Should().Be("async Task M() => await Task.Delay(5);");
    }

    [Fact]
    public void SourceScanner_IgnoresCommentsAndStrings()
    {
        const string sample = "class C\r\n{\r\n"
            + "    // Task.Delay(1) in a line comment\r\n"
            + "    /* Thread.Sleep(1) in a\r\n       block comment */\r\n"
            + "    string a = \"Thread.Sleep\";\r\n"
            + "    string b = @\"Task.Delay \"\"quoted\"\" \";\r\n"
            + "    string c = \"\"\"Task.Delay \"raw\" \"\"\";\r\n"
            + "    string d = $\"{a} Task.Delay {(a.Length > 0 ? \"x\" : \"y\")}\";\r\n"
            + "    char e = '\"';\r\n"
            + "    void M() => Thread.Sleep(2);\r\n"
            + "}\r\n";

        var found = SourceScanner.FindInText("C.cs", sample, s_banned);

        found.Should().ContainSingle("only the real call on the last code line counts").Which.Line.Should().Be(11);
    }

    [Fact]
    public void SourceScanner_InterpolationHole_IsScannedAsCode()
    {
        const string sample = "class C\r\n{\r\n"
            + "    string a = $\"Thread.Sleep\";\r\n"
            + "    string b = $\"x {Thread.Sleep(1)} y\";\r\n"
            + "    string c = $@\"{{Task.Delay}} {(true ? \"Task.Delay\" : \"\")}\";\r\n"
            + "    string d = $\"{$\"{Task.Delay(1)}\"}\";\r\n"
            + "}\r\n";

        var found = SourceScanner.FindInText("C.cs", sample, s_banned);

        found.Select(match => match.Line).Should().Equal([4, 6], "a hole holds code; text, escaped braces and strings in a hole do not");
    }

    [Fact]
    public void SourceScanner_NamespaceFilter_SelectsByFileScopedNamespace()
    {
        const string sample = "// namespace NetworkTester.Engine.Timing;\r\nnamespace NetworkTester.Engine.Runners.UdpEcho;\r\n";

        SourceScanner.IsInNamespace(sample, "NetworkTester.Engine.Runners").Should().BeTrue();
        SourceScanner.IsInNamespace(sample, "NetworkTester.Engine.Run").Should().BeFalse("a prefix ends at a dot");
        SourceScanner.IsInNamespace(sample, "NetworkTester.Engine.Timing").Should().BeFalse("a comment is not a declaration");
    }

    [Fact]
    public void SourceScanner_Files_UnknownProject_Throws()
    {
        var act = () => SourceScanner.Files("NetworkTester.DoesNotExist");

        act.Should().Throw<DirectoryNotFoundException>();
    }

    [Fact]
    public void SourceScanner_StringLiterals_ReturnRawContentWithLine()
    {
        const string sample = "class C\r\n{\r\n    string p = @\"C:\\Tools\\x\";\r\n    string q = \"\\\\\\\\host\\\\share\";\r\n}\r\n";

        var literals = SourceScanner.StringLiteralsInText("C.cs", sample);

        literals.Select(literal => (literal.Line, literal.Text)).Should().Equal((3, @"C:\Tools\x"), (4, @"\\\\host\\share"));
    }

    [Fact]
    public void SourceScanner_Rs0030Region_SkippedOnlyWhenAsked()
    {
        const string sample = "class C\r\n{\r\n"
            + "#pragma warning disable RS0030 // reviewed: the one allowed call\r\n"
            + "    void M() => Thread.Sleep(1);\r\n"
            + "#pragma warning restore RS0030\r\n"
            + "    void N() => Thread.Sleep(1);\r\n}\r\n";

        SourceScanner.FindInText("C.cs", sample, s_banned).Select(m => m.Line).Should().Equal(4, 6);
        SourceScanner.FindInText("C.cs", sample, s_banned, skipRs0030Regions: true).Select(m => m.Line).Should().Equal(6);
    }

    [Fact]
    public void XamlScanner_HexLiteral_FoundButCharacterReferenceIgnored()
    {
        var xaml = Header + "  <StackPanel>\n    <Border Background=\"#FF0000\" />\n    <TextBlock Text=\"HQ &#x2194; B\" />\n"
            + "    <TextBlock>#ABC</TextBlock>\n  </StackPanel>\n" + Footer;

        var found = XamlScanner.HexColourLiteralsInText(xaml);

        found.Select(hit => (hit.Line, hit.Value)).Should().Equal((7, "#FF0000"), (9, "#ABC"));
    }

    [Fact]
    public void XamlScanner_BindingToMissingProperty_Reported()
    {
        var xaml = Header + "  <StackPanel>\n    <TextBlock Text=\"{Binding Title}\" />\n    <TextBlock Text=\"{Binding Nope}\" />\n"
            + "  </StackPanel>\n" + Footer;

        var bindings = XamlScanner.BindingsInText(xaml, typeof(ScannerSampleModel).Assembly);

        bindings.Should().HaveCount(2).And.OnlyContain(b => b.DataContextType == typeof(ScannerSampleModel));
        XamlScanner.TryResolvePath(typeof(ScannerSampleModel), bindings[0].Path, out _).Should().BeTrue();
        XamlScanner.TryResolvePath(typeof(ScannerSampleModel), bindings[1].Path, out var error).Should().BeFalse();
        error.Should().Contain("Nope").And.Contain(nameof(ScannerSampleModel));
        bindings[1].Line.Should().Be(8);
    }

    [Fact]
    public void XamlScanner_ElementNameAndRelativeSourceBindings_Skipped()
    {
        var xaml = Header + "  <StackPanel x:Name=\"Root\">\n"
            + "    <TextBlock Text=\"{Binding ActualWidth, ElementName=Root}\" />\n"
            + "    <TextBlock Text=\"{Binding Tag, RelativeSource={RelativeSource AncestorType=StackPanel}}\" />\n"
            + "    <TextBlock Text=\"{Binding}\" />\n"
            + "    <TextBlock Text=\"{Binding Title, Mode=OneWay}\" />\n"
            + "  </StackPanel>\n" + Footer;

        var kinds = XamlScanner.BindingsInText(xaml, typeof(ScannerSampleModel).Assembly).Select(b => b.Kind);

        kinds.Should().Equal(XamlBindingKind.ElementName, XamlBindingKind.RelativeSource, XamlBindingKind.NoPath,
            XamlBindingKind.DataContextPath);
    }

    [Fact]
    public void XamlScanner_DataTemplateWithoutDataType_Reported()
    {
        var xaml = Header + "  <ItemsControl ItemsSource=\"{Binding Items}\">\n    <ItemsControl.ItemTemplate>\n"
            + "      <DataTemplate>\n        <TextBlock Text=\"{Binding Label}\" />\n      </DataTemplate>\n"
            + "    </ItemsControl.ItemTemplate>\n  </ItemsControl>\n" + Footer;

        var bindings = XamlScanner.BindingsInText(xaml, typeof(ScannerSampleModel).Assembly);

        bindings.Should().HaveCount(2);
        bindings[0].DataContextType.Should().Be<ScannerSampleModel>();
        bindings[1].Path.Should().Be("Label");
        bindings[1].DataContextType.Should().BeNull("a DataTemplate without DataType has no known data context (G12)");
    }

    [Fact]
    public void XamlScanner_DataTemplateDataType_ScopesItemBindings()
    {
        var xaml = Header + "  <ItemsControl ItemsSource=\"{Binding Items}\">\n    <ItemsControl.ItemTemplate>\n"
            + "      <DataTemplate DataType=\"{x:Type t:ScannerSampleItem}\">\n        <TextBlock Text=\"{Binding Label}\" />\n"
            + "        <TextBlock Text=\"{Binding Title}\" />\n      </DataTemplate>\n"
            + "    </ItemsControl.ItemTemplate>\n  </ItemsControl>\n" + Footer;

        var bindings = XamlScanner.BindingsInText(xaml, typeof(ScannerSampleModel).Assembly);

        bindings[1].DataContextType.Should().Be<ScannerSampleItem>();
        XamlScanner.TryResolvePath(typeof(ScannerSampleItem), bindings[1].Path, out _).Should().BeTrue();
        XamlScanner.TryResolvePath(typeof(ScannerSampleItem), bindings[2].Path, out _).Should().BeFalse("Title lives on the model");
    }

    [Fact]
    public void XamlScanner_IndexerPath_ResolvesThroughElementType()
    {
        XamlScanner.TryResolvePath(typeof(ScannerSampleModel), "Items[0].Label", out _).Should().BeTrue();
        XamlScanner.TryResolvePath(typeof(ScannerSampleModel), "Items[0].Nope", out var error).Should().BeFalse();
        error.Should().Contain(nameof(ScannerSampleItem));
    }

    [Fact]
    public void XamlScanner_StyleUsages_ReadsStaticResourceKey()
    {
        var xaml = Header + "  <StackPanel>\n    <Button Style=\"{StaticResource Button.Primary}\" />\n"
            + "    <TextBlock Style=\"{DynamicResource Text.Muted}\" />\n  </StackPanel>\n" + Footer;

        var usages = XamlScanner.StyleUsagesInText(xaml);

        usages.Select(u => (u.Line, u.Element, u.StyleKey)).Should().Equal((7, "Button", "Button.Primary"), (8, "TextBlock", "Text.Muted"));
    }

    [Fact]
    public void XamlScanner_ResolveTypeName_UsesTheElementsXmlns()
    {
        var xaml = Header + "  <StackPanel>\n    <t:ScannerSampleModel Style=\"{StaticResource Sample}\" />\n"
            + "    <Button Style=\"{StaticResource Button.Primary}\" />\n  </StackPanel>\n" + Footer;
        var appAssembly = typeof(ScannerSelfTests).Assembly;

        var types = XamlScanner.StyleUsagesInText(xaml).Select(u => XamlScanner.ResolveTypeName(u.ElementName, appAssembly));

        types.Should().Equal(typeof(ScannerSampleModel), typeof(System.Windows.Controls.Button));
    }
}
