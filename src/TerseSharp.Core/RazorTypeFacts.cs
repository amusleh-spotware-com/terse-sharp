using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed class RazorTypeFacts(INamedTypeSymbol type)
{
    private const string Component = "global::Microsoft.AspNetCore.Components.IComponent";

    private static readonly ConditionalWeakTable<Compilation, ConcurrentDictionary<string, INamedTypeSymbol?>> Named = [];
    private static readonly ConditionalWeakTable<INamedTypeSymbol, RazorTypeFacts> Known = [];

    private readonly Lazy<bool> isComponent = new(() => type.AllInterfaces.Any(static contract => contract.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) is Component));
    private readonly Lazy<string> shown = new(() => type.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat));
    private readonly Lazy<RazorComponent> described = new(() => RazorSemantics.Read(type));

    public bool IsComponent => isComponent.Value;

    public string Shown => shown.Value;

    public RazorComponent Described => described.Value;

    public static RazorTypeFacts For(INamedTypeSymbol type) => Known.GetValue(type, static asked => new(asked));

    public static INamedTypeSymbol? Find(Compilation compilation, string name) =>
        Named.GetOrCreateValue(compilation).GetOrAdd(name, static (asked, held) => held.GetTypeByMetadataName(asked) ?? RazorGenericTypes.Find(held, asked), compilation);
}
