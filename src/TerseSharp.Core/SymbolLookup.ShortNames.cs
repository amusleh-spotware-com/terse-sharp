using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FindSymbols;

namespace TerseSharp.Core;

public static partial class SymbolLookup
{
    internal static async Task<string> ShortestAsync(LoadedWorkspace workspace, ISymbol symbol, string ids, CancellationToken cancellationToken)
    {
        var id = SymbolId.From(symbol).Value;
        var reference = OutlineService.Reference(symbol, ids);
        var resolves = string.Equals(reference, id, StringComparison.Ordinal)
            || await NamesOneSymbolAsync(workspace, reference, cancellationToken).ConfigureAwait(false);

        return resolves ? reference : id;
    }

    private static async Task<bool> NamesOneSymbolAsync(LoadedWorkspace workspace, string reference, CancellationToken cancellationToken)
    {
        if (SymbolReference.Parse(reference) is not { } query)
            return false;

        var declared = await SymbolFinder
            .FindSourceDeclarationsAsync(workspace.Solution, SymbolReference.Searched(query), ignoreCase: false, cancellationToken)
            .ConfigureAwait(false);
        ISymbol[] named = [.. SymbolReference.Expanded(declared, query)];

        return named.Length <= NameCap
            && named.Where(symbol => SymbolReference.Matches(symbol, query)).DistinctBy(Describe, StringComparer.Ordinal).Take(2).Count() is 1;
    }
}
