using System.Collections.Frozen;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.CodeRules;

internal sealed record ExtendedNames(ILookup<string, string[]> Written, FrozenSet<string> Edited, FrozenSet<string> Added)
{
    private static readonly ConditionalWeakTable<Compilation, ExtendedNames> Known = [];
    private static readonly ConditionalWeakTable<Compilation, Origin> Origins = [];

    public static ExtendedNames For(Compilation compilation) => Known.GetValue(compilation, Read);

    public static void Derive(Compilation before, Compilation after, string[] edited) => Origins.AddOrUpdate(after, new(new(before), edited));

    public bool Holds(string name) => Added.Contains(name) || Written[name].Any(paths => !Array.Exists(paths, Edited.Contains));

    private static ExtendedNames Read(Compilation compilation) =>
        Origins.TryGetValue(compilation, out var origin) && origin.Before.TryGetTarget(out var before) && Known.TryGetValue(before, out var held)
            ? held.Moved(compilation, origin.Edited)
            : new(DerivationMap.Types(compilation.Assembly.GlobalNamespace).SelectMany(Extending).ToLookup(static found => found.Name, static found => found.Paths, StringComparer.Ordinal), [], []);

    private ExtendedNames Moved(Compilation compilation, string[] paths)
    {
        var edited = Edited.Union(paths, StringComparer.Ordinal).ToFrozenSet(StringComparer.Ordinal);
        var types = compilation.SyntaxTrees.Where(tree => edited.Contains(tree.FilePath)).SelectMany(tree => Declared(compilation, tree));

        return this with { Edited = edited, Added = types.SelectMany(DerivationMap.Named).ToFrozenSet(StringComparer.Ordinal) };
    }

    private static IEnumerable<INamedTypeSymbol> Declared(Compilation compilation, SyntaxTree tree)
    {
        var model = Impact.SharedModels.ModelOf(compilation, tree);

        return tree.GetRoot().DescendantNodes(DeclaredNameIndex.Container).Select(node => model.GetDeclaredSymbol(node)).OfType<INamedTypeSymbol>();
    }

    private static IEnumerable<Extension> Extending(INamedTypeSymbol type)
    {
        string[] paths = [.. type.DeclaringSyntaxReferences.Select(static reference => reference.SyntaxTree.FilePath)];

        return DerivationMap.Named(type).Select(name => new Extension(name, paths));
    }

    private readonly record struct Extension(string Name, string[] Paths);

    private sealed record Origin(WeakReference<Compilation> Before, string[] Edited);
}
