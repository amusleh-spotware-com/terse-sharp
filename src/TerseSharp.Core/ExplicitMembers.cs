using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class ExplicitMembers
{
    private static readonly ConditionalWeakTable<Compilation, ISymbol[]> Bound = [];

    public static async Task<ISymbol[]> OfAsync(Compilation compilation, IEnumerable<Document> documents, CancellationToken cancellationToken)
    {
        if (Bound.TryGetValue(compilation, out var known))
            return known;

        var walk = new DeclarationWalk(static _ => true);
        HashSet<ISymbol> found = [with(SymbolEqualityComparer.Default)];

        foreach (var document in documents)
        {
            if (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root)
                continue;

            var model = compilation.GetSemanticModel(root.SyntaxTree);

            foreach (var declaration in walk.In(root).Where(static declaration => declaration.IsExplicit))
                found.UnionWith(declaration.Bound(model, cancellationToken));
        }

        ISymbol[] bound = [.. found];

        Bound.TryAdd(compilation, bound);

        return bound;
    }
}
