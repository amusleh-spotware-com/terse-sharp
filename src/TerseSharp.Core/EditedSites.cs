using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

internal readonly record struct EditedSite(DocumentId Document, int Before, int After);

internal static class EditedSites
{
    public static async Task<EditedSite[]> OfAsync(SolutionChange change, CancellationToken cancellationToken)
    {
        List<EditedSite> sites = [];

        foreach (var id in change.Changed)
        {
            if (change.Before.GetDocument(id) is not { } before
                || change.After.GetDocument(id) is not { } after
                || await before.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root)
            {
                continue;
            }

            TextChange[] edits = [.. await after.GetTextChangesAsync(before, cancellationToken).ConfigureAwait(false)];

            sites.AddRange(edits.SelectMany(edit => Anchors(root, edit.Span)).Distinct().Select(end => new EditedSite(id, end, Moved(edits, end))));
        }

        return [.. sites];
    }

    public static async Task<ISymbol?> ReachedAsync(Document? document, int end, CancellationToken cancellationToken)
    {
        if (document is null
            || await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root
            || NodeEnding(root, end) is not { } node)
        {
            return null;
        }

        return (await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false))?.GetSymbolInfo(node, cancellationToken).Symbol?.OriginalDefinition;
    }

    internal static int Moved(TextChange[] edits, int end) =>
        end + edits.Where(edit => edit.Span.Start < end).Sum(static edit => (edit.NewText?.Length ?? 0) - edit.Span.Length);

    internal static SyntaxNode? NodeEnding(SyntaxNode root, int end)
    {
        if (end < 1 || end > root.FullSpan.End)
            return null;

        var token = root.FindToken(end - 1);

        return token.Span.Contains(end - 1) && Named(token.Parent) ? token.Parent : null;
    }

    private static bool Named(SyntaxNode? node) =>
        node is SimpleNameSyntax or BaseObjectCreationExpressionSyntax or ConstructorInitializerSyntax;

    private static IEnumerable<int> Anchors(SyntaxNode root, TextSpan edited) => root
        .DescendantTokens(TextSpan.FromBounds(Math.Max(0, edited.Start - 1), Math.Min(root.FullSpan.End, edited.End + 1)))
        .SelectMany(static token => token.Parent?.AncestorsAndSelf().TakeWhile(static node => node is not MemberDeclarationSyntax) ?? [])
        .Select(Anchor)
        .Where(static end => end > 0);

    private static int Anchor(SyntaxNode node) => node switch
    {
        SimpleNameSyntax name => name.Identifier.Span.End,
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } => access.Name.Identifier.Span.End,
        InvocationExpressionSyntax { Expression: MemberBindingExpressionSyntax binding } => binding.Name.Identifier.Span.End,
        InvocationExpressionSyntax { Expression: SimpleNameSyntax called } => called.Identifier.Span.End,
        BaseObjectCreationExpressionSyntax creation => creation.NewKeyword.Span.End,
        ConstructorInitializerSyntax initializer => initializer.ThisOrBaseKeyword.Span.End,
        _ => 0,
    };
}
