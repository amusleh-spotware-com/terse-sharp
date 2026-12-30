using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal static class UnprovenMembers
{
    public static HashSet<ISymbol> In(SemanticModel model, Func<ISymbol, bool> isCandidate, CancellationToken cancellationToken)
    {
        var root = model.SyntaxTree.GetRoot(cancellationToken);
        var unproven = Declared(root, model, isCandidate, cancellationToken);

        if (unproven.Count is 0)
            return unproven;

        var names = unproven.Select(static member => member.Name).ToHashSet(StringComparer.Ordinal);

        foreach (var name in root.DescendantNodes().OfType<SimpleNameSyntax>())
        {
            if (names.Contains(name.Identifier.ValueText)
                && model.GetSymbolInfo(name, cancellationToken).Symbol?.OriginalDefinition is { } used
                && unproven.Remove(used)
                && unproven.Count is 0)
            {
                break;
            }
        }

        return unproven;
    }

    private static HashSet<ISymbol> Declared(SyntaxNode root, SemanticModel model, Func<ISymbol, bool> isCandidate, CancellationToken cancellationToken)
    {
        HashSet<ISymbol> declared = [with(SymbolEqualityComparer.Default)];

        foreach (var type in Types(root, model, cancellationToken))
            declared.UnionWith(type.GetMembers().Where(member => IsDeclaredIn(member, model.SyntaxTree) && isCandidate(member)));

        return declared;
    }

    private static bool IsDeclaredIn(ISymbol member, SyntaxTree tree)
    {
        foreach (var location in member.Locations)
        {
            if (location.SourceTree == tree)
                return true;
        }

        return false;
    }

    private static IEnumerable<INamedTypeSymbol> Types(SyntaxNode root, SemanticModel model, CancellationToken cancellationToken)
    {
        if (root is CompilationUnitSyntax unit && model.GetDeclaredSymbol(unit, cancellationToken) is { ContainingType: { } program })
            yield return program;

        foreach (var type in root.DescendantNodes(static node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax or TypeDeclarationSyntax).OfType<TypeDeclarationSyntax>())
        {
            if (model.GetDeclaredSymbol(type, cancellationToken) is { } symbol)
                yield return symbol;
        }
    }
}
