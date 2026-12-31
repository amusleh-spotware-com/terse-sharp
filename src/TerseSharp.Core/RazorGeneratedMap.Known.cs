using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

public static partial class RazorGeneratedMap
{
    private const int HeadLength = 512;

    public static ISymbol Known(ISymbol symbol)
    {
        if (Outermost(symbol) is not INamedTypeSymbol type)
            return symbol;

        foreach (var part in type.DeclaringSyntaxReferences)
        {
            if (NewSource(part.SyntaxTree) is { } razor)
                Sources[part.SyntaxTree.FilePath] = razor;
        }

        return symbol;
    }

    private static string? NewSource(SyntaxTree tree) =>
        RazorFiles.IsGenerated(tree.FilePath) && SourceOf(tree.FilePath) is null && tree.TryGetText(out var text)
            ? RazorPathOf(text.ToString(new TextSpan(0, Math.Min(HeadLength, text.Length))))
            : null;

    private static ISymbol Outermost(ISymbol symbol)
    {
        var outer = symbol;

        while (outer.ContainingType is { } containing)
            outer = containing;

        return outer;
    }
}
