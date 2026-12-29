using System.Collections.Immutable;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed record XamlTypes(ImmutableArray<Compilation> Compilations)
{
    public static async Task<XamlTypes> LoadAsync(IReadOnlyList<Project> owners, CancellationToken cancellationToken)
    {
        var compilations = ImmutableArray.CreateBuilder<Compilation>(owners.Count);

        foreach (var owner in owners)
        {
            if (await owner.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is { } compilation)
                compilations.Add(compilation);
        }

        return new(compilations.ToImmutable());
    }

    public static IPropertySymbol? Property(INamedTypeSymbol? type, string? path)
    {
        IPropertySymbol? found = null;
        var current = type;

        foreach (var segment in path?.Split('.') ?? [])
        {
            found = Readable(current, segment);
            current = found?.Type as INamedTypeSymbol;
        }

        return found;
    }

    public INamedTypeSymbol? Find(string metadataName) =>
        Compilations.Select(compilation => compilation.GetTypeByMetadataName(metadataName)).FirstOrDefault(static type => type is not null);

    public INamedTypeSymbol? OfElement(XElement? element) => element is null ? null : Mapped(element.Name.Namespace, element.Name.LocalName);

    public INamedTypeSymbol? Named(string written, XElement scope)
    {
        var name = XamlExtension.Parse(written) is { } extension ? Quoted(extension) : written;
        var separator = name?.IndexOf(':', StringComparison.Ordinal) ?? -1;

        return separator > 0 ? Mapped(scope.GetNamespaceOfPrefix(name![..separator]), name[(separator + 1)..]) : null;
    }

    private static string? Quoted(XamlExtension extension) =>
        extension.Name is "x:Type" ? extension.Positional ?? extension.Argument("TypeName") : null;

    private static IPropertySymbol? Readable(INamedTypeSymbol? type, string name) => type is null
        ? null
        : XamlBindingService.Members(type, name).OfType<IPropertySymbol>().FirstOrDefault(static property => property is { DeclaredAccessibility: Accessibility.Public, IsStatic: false });

    private INamedTypeSymbol? Mapped(XNamespace? space, string name) =>
        space is not null && XamlDocument.ClrNamespace(space.NamespaceName) is { Length: > 0 } declared ? Find(declared + "." + name) : null;
}

internal static class XamlContexts
{
    private const string Context = "DataContext";

    private static readonly XNamespace Design = "http://schemas.microsoft.com/expression/blend/2008";

    public static INamedTypeSymbol? TypeOf(XamlPage page, XElement element)
    {
        foreach (var scope in element.AncestorsAndSelf())
        {
            if (Declared(scope) is { } declared)
                return page.Types?.Named(declared, scope);

            if (SetsItsOwn(scope) || HoldsItems(scope) || IsForeign(scope))
                return null;
        }

        return null;
    }

    private static string? Declared(XElement scope) =>
        scope.Attribute(XamlMarkup.Language + "DataType")?.Value
        ?? (XamlMarkup.IsTemplate(scope) ? scope.Attribute("DataType")?.Value : null)
        ?? Designed(XamlExtension.Parse(scope.Attribute(Design + Context)?.Value));

    private static string? Designed(XamlExtension? instance) => instance is { Name: "d:DesignInstance" } && instance.Argument("CreateList") is null
        ? instance.Positional ?? instance.Argument("Type")
        : null;

    private static bool SetsItsOwn(XElement scope) =>
        scope.Attribute(Context) is not null || scope.Attribute(Design + Context) is not null || XamlMarkup.Member(scope, Context) is not null;

    private static bool HoldsItems(XElement scope) => XamlMarkup.IsTemplate(scope) || Last(scope.Name.LocalName) is "Resources" or "Columns" or "View" or "Style" or "ResourceDictionary";

    private static ReadOnlySpan<char> Last(string name) => name.AsSpan(name.LastIndexOf('.') + 1);

    private static bool IsForeign(XElement scope) => !XamlMarkup.IsFramework(scope) && scope.Parent is not null;
}
