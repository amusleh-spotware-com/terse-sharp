using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.FindSymbols;

namespace TerseSharp.Core;

internal static class WrittenReferences
{
    public static IEnumerable<ReferenceLocation> Of(ISymbol symbol, IEnumerable<ReferencedSymbol> references)
    {
        var constructor = symbol is IMethodSymbol { MethodKind: MethodKind.Constructor };

        return references
            .SelectMany(static reference => reference.Locations)
            .Where(location => !location.IsImplicit || (constructor && CreatesByTargetType(location.Location)));
    }

    private static bool CreatesByTargetType(Location location) =>
        location.SourceTree?.GetRoot().FindToken(location.SourceSpan.Start).IsKind(SyntaxKind.NewKeyword) is true;
}
