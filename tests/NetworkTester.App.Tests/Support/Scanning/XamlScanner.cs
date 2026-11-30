using System.Collections.Concurrent;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Support.Scanning;

/// <summary>
/// Reads the App's XAML as XML (line numbers kept) for the U-14 rules: hex colours, bindings resolved against the
/// view-model type in scope, keyed style usages and their target types. Paths are repository-relative, '/' separated.
/// </summary>
internal static partial class XamlScanner
{
    public const string InMemoryPath = "(in memory)";

    private const string AppProject = "NetworkTester.App";
    private const string ClrNamespacePrefix = "clr-namespace:";

    private static readonly XNamespace s_presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace s_xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly XNamespace s_design = "http://schemas.microsoft.com/expression/blend/2008";
    private static readonly string[] s_wpfAssemblies = ["PresentationFramework", "PresentationCore", "WindowsBase"];
    private static readonly string[] s_dataTemplates = ["DataTemplate", "HierarchicalDataTemplate"];
    private static readonly ConcurrentDictionary<string, Type?> s_wpfTypes = new(StringComparer.Ordinal);

    public static IReadOnlyList<string> Files() => FilesUnder(string.Empty);

    public static XDocument Load(string relativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        return XDocument.Load(Path.Combine(RepositoryRootLocator.Path, relativePath), LoadOptions.SetLineInfo);
    }

    public static IReadOnlyList<(string RelativePath, int Line, string Value)> HexColourLiterals(string relativePath) =>
        HexColourLiterals(relativePath, Load(relativePath));

    public static IReadOnlyList<(string RelativePath, int Line, string Value)> HexColourLiteralsInText(string xaml) =>
        HexColourLiterals(InMemoryPath, Parse(xaml));

    public static IReadOnlyList<XamlBinding> Bindings(string relativePath, Assembly appAssembly) =>
        Bindings(relativePath, Load(relativePath), appAssembly);

    public static IReadOnlyList<XamlBinding> BindingsInText(string xaml, Assembly appAssembly) =>
        Bindings(InMemoryPath, Parse(xaml), appAssembly);

    /// <summary>Every <c>Style="{StaticResource …}"</c>; <c>ElementName</c> keeps the element's xmlns for <see cref="ResolveTypeName"/>.</summary>
    public static IReadOnlyList<(string RelativePath, int Line, string Element, string StyleKey, XName ElementName)> StyleUsages(string relativePath) =>
        StyleUsages(relativePath, Load(relativePath));

    public static IReadOnlyList<(string RelativePath, int Line, string Element, string StyleKey, XName ElementName)> StyleUsagesInText(string xaml) =>
        StyleUsages(InMemoryPath, Parse(xaml));

    /// <summary>
    /// x:Key → TargetType over <c>Theme/*.xaml</c>, as an <see cref="XName"/> in the namespace its prefix maps to
    /// (<c>{x:Type …}</c> unwrapped), so <see cref="ResolveTypeName"/> resolves it through its xmlns; empty until PRP 15.
    /// </summary>
    public static IReadOnlyDictionary<string, XName> KeyedStyleTargetTypes()
    {
        var keyed = new Dictionary<string, XName>(StringComparer.Ordinal);
        foreach (var file in FilesUnder("Theme/").Where(file => file.Count(c => c == '/') == 3))
        {
            foreach (var style in Load(file).Descendants(s_presentation + "Style"))
            {
                var key = (string?)style.Attribute(s_xaml + "Key");
                var target = (string?)style.Attribute("TargetType");
                if (key is not null && target is not null)
                {
                    keyed[key] = QualifyTypeName(style, UnwrapTypeName(target));
                }
            }
        }

        return keyed;
    }

    /// <summary>
    /// Walks <paramref name="path"/> (<c>A.B[0].C</c>) over public instance properties. Attached-property segments and
    /// segments past an <see cref="object"/>-typed step cannot be checked and count as resolved.
    /// </summary>
    public static bool TryResolvePath(Type type, string path, out string? error)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(path);
        error = null;
        if (path.Contains('(', StringComparison.Ordinal))
        {
            return true;
        }

        var current = type;
        foreach (Match segment in PathSegment().Matches(path))
        {
            if (current == typeof(object))
            {
                return true;
            }

            if (segment.Value.StartsWith('['))
            {
                var element = ElementTypeOf(current);
                if (element is null)
                {
                    return true;
                }

                current = element;
                continue;
            }

            var property = FindProperty(current, segment.Value);
            if (property is null)
            {
                error = $"'{segment.Value}' is not a public property of {current.Name}";
                return false;
            }

            current = property.PropertyType;
        }

        return true;
    }

    /// <summary>
    /// A XAML type name resolved through its xmlns: the WPF presentation namespace maps to WPF types,
    /// <c>clr-namespace:NS[;assembly=A]</c> to <c>NS.Name</c> (assembly omitted = <paramref name="appAssembly"/>);
    /// anything else, or no such type, is null.
    /// </summary>
    public static Type? ResolveTypeName(XName name, Assembly appAssembly)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(appAssembly);
        if (name.Namespace.NamespaceName.StartsWith(ClrNamespacePrefix, StringComparison.Ordinal))
        {
            var parts = name.Namespace.NamespaceName[ClrNamespacePrefix.Length..].Split(';');
            var assemblyPart = parts.Skip(1).FirstOrDefault(p => p.StartsWith("assembly=", StringComparison.Ordinal));
            var assembly = assemblyPart is null ? appAssembly : Assembly.Load(assemblyPart["assembly=".Length..]);
            return assembly.GetType(parts[0] + "." + name.LocalName);
        }

        return name.Namespace == s_presentation ? WpfType(name.LocalName) : null;
    }

    private static IReadOnlyList<string> FilesUnder(string folderInApp)
    {
        var project = SourceScanner.ProjectDirectory(AppProject);
        return [.. Directory.EnumerateFiles(project, "*.xaml", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(project, path).Replace('\\', '/'))
            .Where(path => !path.StartsWith("bin/", StringComparison.OrdinalIgnoreCase)
                && !path.StartsWith("obj/", StringComparison.OrdinalIgnoreCase)
                && path.StartsWith(folderInApp, StringComparison.OrdinalIgnoreCase))
            .Select(path => "src/" + AppProject + "/" + path)
            .Order(StringComparer.Ordinal)];
    }

    private static XDocument Parse(string xaml)
    {
        ArgumentNullException.ThrowIfNull(xaml);
        return XDocument.Parse(xaml, LoadOptions.SetLineInfo);
    }

    private static int LineOf(XObject node) => ((IXmlLineInfo)node).HasLineInfo() ? ((IXmlLineInfo)node).LineNumber : 0;

    private static List<(string, int, string)> HexColourLiterals(string relativePath, XDocument document)
    {
        var found = new List<(string, int, string)>();
        foreach (var element in document.Descendants())
        {
            found.AddRange(element.Attributes()
                .Where(attribute => !attribute.IsNamespaceDeclaration)
                .SelectMany(attribute => HexColour().Matches(attribute.Value)
                    .Select(match => (relativePath, LineOf(attribute), match.Value))));
        }

        found.AddRange(document.DescendantNodes().OfType<XText>()
            .SelectMany(text => HexColour().Matches(text.Value).Select(match => (relativePath, LineOf(text), match.Value))));
        return found;
    }

    private static List<(string, int, string, string, XName)> StyleUsages(string relativePath, XDocument document) =>
        [.. document.Descendants()
            .Select(element => (Element: element, Style: element.Attribute("Style")))
            .Where(pair => pair.Style is not null && pair.Style.Value.StartsWith('{'))
            .Select(pair => (Pair: pair, Markup: MarkupExtension.Parse(pair.Style!.Value)))
            .Where(x => x.Markup.Name is "StaticResource" or "DynamicResource")
            .Select(x => (relativePath, LineOf(x.Pair.Style!), QualifiedName(x.Pair.Element),
                x.Markup.Positional ?? x.Markup.Named.GetValueOrDefault("ResourceKey") ?? string.Empty, x.Pair.Element.Name))];

    private static string QualifiedName(XElement element)
    {
        var prefix = element.GetPrefixOfNamespace(element.Name.Namespace);
        return string.IsNullOrEmpty(prefix) ? element.Name.LocalName : prefix + ":" + element.Name.LocalName;
    }

    private static List<XamlBinding> Bindings(string relativePath, XDocument document, Assembly appAssembly)
    {
        ArgumentNullException.ThrowIfNull(appAssembly);
        var found = new List<XamlBinding>();
        if (document.Root is { } root)
        {
            Walk(relativePath, root, scope: null, appAssembly, found);
        }

        return found;
    }

    private static void Walk(string relativePath, XElement element, Type? scope, Assembly appAssembly, List<XamlBinding> found)
    {
        var own = OwnScope(element, scope, appAssembly);
        var childScope = own;
        foreach (var attribute in element.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.Namespace != s_design))
        {
            if (!attribute.Value.StartsWith("{Binding", StringComparison.Ordinal)
                && !attribute.Value.StartsWith("{TemplateBinding", StringComparison.Ordinal))
            {
                continue;
            }

            var isDataContext = attribute.Name == "DataContext";
            var binding = ToBinding(relativePath, element, attribute.Name.LocalName, LineOf(attribute),
                MarkupExtension.Parse(attribute.Value), isDataContext ? scope : own);
            found.Add(binding);
            if (isDataContext)
            {
                childScope = BoundType(binding);
            }
        }

        if (element.Name == s_presentation + "Binding")
        {
            var named = element.Attributes().Where(a => !a.IsNamespaceDeclaration)
                .ToDictionary(a => a.Name.LocalName, a => a.Value, StringComparer.Ordinal);
            found.Add(ToBinding(relativePath, element, "(element)", LineOf(element),
                new MarkupExtension("Binding", null, named), own));
        }

        foreach (var child in element.Elements())
        {
            Walk(relativePath, child, childScope, appAssembly, found);
        }
    }

    private static Type? OwnScope(XElement element, Type? inherited, Assembly appAssembly)
    {
        if (element.Name.Namespace == s_presentation && s_dataTemplates.Contains(element.Name.LocalName))
        {
            var dataType = element.Attribute("DataType") ?? element.Attribute(s_design + "DataType");
            return dataType is null ? null : ResolveXamlType(element, UnwrapTypeName(dataType.Value), appAssembly, LineOf(dataType));
        }

        if (element.Attribute(s_design + "DataContext") is { } designContext)
        {
            var markup = MarkupExtension.Parse(designContext.Value);
            var typeName = markup.Named.GetValueOrDefault("Type") ?? markup.Positional;
            if (markup.Name.EndsWith("DesignInstance", StringComparison.Ordinal) && typeName is not null)
            {
                return ResolveXamlType(element, UnwrapTypeName(typeName), appAssembly, LineOf(designContext));
            }
        }

        return inherited;
    }

    private static XamlBinding ToBinding(string relativePath, XElement element, string attribute, int line,
        MarkupExtension markup, Type? scope)
    {
        var path = markup.Named.GetValueOrDefault("Path") ?? markup.Positional ?? string.Empty;
        var kind = markup.Name == "TemplateBinding" ? XamlBindingKind.TemplateBinding
            : markup.Named.ContainsKey("ElementName") ? XamlBindingKind.ElementName
            : markup.Named.ContainsKey("RelativeSource") ? XamlBindingKind.RelativeSource
            : markup.Named.ContainsKey("Source") ? XamlBindingKind.Source
            : path.Length == 0 || path == "." ? XamlBindingKind.NoPath
            : XamlBindingKind.DataContextPath;
        return new XamlBinding(relativePath, line, QualifiedName(element), attribute, path, scope, kind);
    }

    private static Type? BoundType(XamlBinding binding)
    {
        if (binding.Kind != XamlBindingKind.DataContextPath || binding.DataContextType is null)
        {
            return null;
        }

        var current = binding.DataContextType;
        foreach (Match segment in PathSegment().Matches(binding.Path))
        {
            current = segment.Value.StartsWith('[') ? ElementTypeOf(current) : FindProperty(current, segment.Value)?.PropertyType;
            if (current is null)
            {
                return null;
            }
        }

        return current;
    }

    private static Type ResolveXamlType(XElement context, string qualifiedName, Assembly appAssembly, int line) =>
        ResolveTypeName(QualifyTypeName(context, qualifiedName), appAssembly)
            ?? throw new InvalidOperationException($"XAML type '{qualifiedName}' (line {line}) cannot be resolved.");

    // "prefix:Name" (or "Name" in the default xmlns) → the XName its prefix maps to in scope at context.
    private static XName QualifyTypeName(XElement context, string qualifiedName)
    {
        var colon = qualifiedName.IndexOf(':', StringComparison.Ordinal);
        var prefix = colon < 0 ? string.Empty : qualifiedName[..colon];
        var name = colon < 0 ? qualifiedName : qualifiedName[(colon + 1)..];
        var xmlns = prefix.Length == 0 ? context.GetDefaultNamespace() : context.GetNamespaceOfPrefix(prefix);
        return (xmlns ?? XNamespace.None) + name;
    }

    private static Type? WpfType(string name) =>
        s_wpfTypes.GetOrAdd(name, simpleName => s_wpfAssemblies
            .Select(assembly => Assembly.Load(new AssemblyName(assembly)))
            .SelectMany(assembly => assembly.GetExportedTypes())
            .FirstOrDefault(type => type.Name == simpleName
                && type.Namespace?.StartsWith("System.Windows", StringComparison.Ordinal) == true));

    private static string UnwrapTypeName(string value)
    {
        var trimmed = value.Trim();
        if (!trimmed.StartsWith('{'))
        {
            return trimmed;
        }

        var markup = MarkupExtension.Parse(trimmed);
        return markup.Named.GetValueOrDefault("TypeName") ?? markup.Positional ?? trimmed;
    }

    private static PropertyInfo? FindProperty(Type type, string name)
    {
        var candidates = type.IsInterface
            ? type.GetInterfaces().Prepend(type).SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            : type.GetProperties(BindingFlags.Public | BindingFlags.Instance);
        return candidates.FirstOrDefault(property => property.Name == name && property.GetIndexParameters().Length == 0);
    }

    private static Type? ElementTypeOf(Type type)
    {
        if (type.IsArray)
        {
            return type.GetElementType();
        }

        var enumerable = type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>)
            ? type
            : type.GetInterfaces().FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>));
        return enumerable?.GetGenericArguments()[0];
    }

    // G9: attribute values and element text only; never an XML character reference.
    [GeneratedRegex(@"(?<![&\w])#(?:[0-9A-Fa-f]{8}|[0-9A-Fa-f]{6}|[0-9A-Fa-f]{4}|[0-9A-Fa-f]{3})\b", RegexOptions.CultureInvariant)]
    private static partial Regex HexColour();

    [GeneratedRegex(@"\[[^\]]*\]|[^.\[\]]+", RegexOptions.CultureInvariant)]
    private static partial Regex PathSegment();

    /// <summary>A parsed <c>{Name positional, Key=Value, …}</c>; nested braces are kept whole.</summary>
    private sealed record MarkupExtension(string Name, string? Positional, IReadOnlyDictionary<string, string> Named)
    {
        public static MarkupExtension Parse(string value)
        {
            var body = value.Trim();
            if (body.StartsWith('{') && body.EndsWith('}'))
            {
                body = body[1..^1].Trim();
            }

            var space = body.IndexOfAny([' ', '\t', '\r', '\n']);
            var name = space < 0 ? body : body[..space];
            var rest = space < 0 ? string.Empty : body[(space + 1)..];
            string? positional = null;
            var named = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var part in SplitTopLevel(rest))
            {
                var equals = TopLevelEquals(part);
                if (equals < 0)
                {
                    positional ??= part;
                }
                else
                {
                    named[part[..equals].Trim()] = part[(equals + 1)..].Trim();
                }
            }

            return new MarkupExtension(name, positional, named);
        }

        private static List<string> SplitTopLevel(string text)
        {
            var parts = new List<string>();
            var depth = 0;
            var start = 0;
            for (var i = 0; i < text.Length; i++)
            {
                if (text[i] == '{')
                {
                    depth++;
                }
                else if (text[i] == '}')
                {
                    depth--;
                }
                else if (text[i] == ',' && depth == 0)
                {
                    parts.Add(text[start..i].Trim());
                    start = i + 1;
                }
            }

            parts.Add(text[start..].Trim());
            return [.. parts.Where(part => part.Length > 0)];
        }

        private static int TopLevelEquals(string part)
        {
            var depth = 0;
            for (var i = 0; i < part.Length; i++)
            {
                if (part[i] == '{')
                {
                    depth++;
                }
                else if (part[i] == '}')
                {
                    depth--;
                }
                else if (part[i] == '=' && depth == 0)
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
