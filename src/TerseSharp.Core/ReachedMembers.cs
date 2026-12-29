using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal readonly record struct EditedBuild(Solution Before, Solution After, string Name);

internal static class ReachedMembers
{
    public static async Task<bool> KeptAsync(EditedBuild build, DocumentId[] documents, CancellationToken cancellationToken)
    {
        foreach (var id in documents)
        {
            var before = await CountedAsync(build.Before.GetDocument(id), build.Name, cancellationToken).ConfigureAwait(false);
            var after = await CountedAsync(build.After.GetDocument(id), null, cancellationToken).ConfigureAwait(false);

            if (before.Any(reached => after.GetValueOrDefault(reached.Key) < reached.Value))
                return false;
        }

        return true;
    }

    private static async Task<Dictionary<Member, int>> CountedAsync(Document? document, string? name, CancellationToken cancellationToken)
    {
        if (document is null
            || await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root
            || await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is not { } model)
        {
            return [];
        }

        return root.DescendantNodes()
            .Where(static node => node is SimpleNameSyntax or BaseObjectCreationExpressionSyntax or ConstructorInitializerSyntax)
            .Select(node => model.GetSymbolInfo(node, cancellationToken).Symbol?.OriginalDefinition)
            .OfType<ISymbol>()
            .Where(symbol => name is null || string.Equals(symbol.Name, name, StringComparison.Ordinal))
            .Select(symbol => Declared(symbol, cancellationToken))
            .OfType<Member>()
            .CountBy(static member => member)
            .ToDictionary();
    }

    public static bool Same(ISymbol? left, ISymbol? right, CancellationToken cancellationToken)
    {
        if (left is null || right is null)
            return left is null && right is null;

        return (Declared(left, cancellationToken), Declared(right, cancellationToken)) switch
        {
            (null, null) => SameImplicit(left, right, cancellationToken),
            var (one, other) => one == other,
        };
    }

    private static bool SameImplicit(ISymbol left, ISymbol right, CancellationToken cancellationToken) =>
        left.ContainingType is { } container && Declared(container, cancellationToken) is { } declared
            ? right.ContainingType is { } other && declared == Declared(other, cancellationToken) && string.Equals(Signature(left), Signature(right), StringComparison.Ordinal)
            : string.Equals(left.GetDocumentationCommentId(), right.GetDocumentationCommentId(), StringComparison.Ordinal);

    private static string Signature(ISymbol symbol) => symbol.MetadataName + "(" + string.Join(
        ',',
        symbol is IMethodSymbol method
            ? method.Parameters.Select(parameter => SymbolEqualityComparer.Default.Equals(parameter.Type, symbol.ContainingType) ? "this" : parameter.Type.ToDisplayString())
            : []) + ")";

    private static Member? Declared(ISymbol symbol, CancellationToken cancellationToken) =>
        symbol.DeclaringSyntaxReferences is [var reference, ..]
        && reference.GetSyntax(cancellationToken).FirstAncestorOrSelf<MemberDeclarationSyntax>() is { } declared
            ? new Member(reference.SyntaxTree.FilePath, Ordinal(declared))
            : null;

    private static int Ordinal(MemberDeclarationSyntax declared) => declared.SyntaxTree.GetRoot()
        .DescendantNodes(static node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax or BaseTypeDeclarationSyntax)
        .OfType<MemberDeclarationSyntax>()
        .TakeWhile(member => member != declared)
        .Count();

    private readonly record struct Member(string Path, int Ordinal);
}
