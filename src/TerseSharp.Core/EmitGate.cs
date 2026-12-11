using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

internal static class EmitGate
{
    public static async Task<Diagnostic[]> ErrorsAsync(
        Solution before,
        Solution after,
        IReadOnlyList<DocumentId> changed,
        Func<Diagnostic, bool> reported,
        CancellationToken cancellationToken)
    {
        var suspending = await SuspendingMembersAsync(before, after, changed, cancellationToken).ConfigureAwait(false);
        List<Diagnostic> errors = [];

        foreach (var projectId in suspending.Select(static member => member.Document.ProjectId).Distinct())
        {
            if (after.GetProject(projectId) is { } project && await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is { } compilation)
                errors.AddRange(compilation.Emit(Stream.Null, cancellationToken: cancellationToken).Diagnostics.Where(diagnostic => Introduced(after, suspending, diagnostic) && !reported(diagnostic)));
        }

        return [.. errors];
    }

    internal static List<TextSpan> EditedSpans(SourceText old, SourceText edited)
    {
        var delta = 0;
        List<TextSpan> spans = [];

        foreach (var range in edited.GetChangeRanges(old))
        {
            spans.Add(new TextSpan(range.Span.Start + delta, range.NewLength));
            delta += range.NewLength - range.Span.Length;
        }

        return spans;
    }

    private static bool Introduced(Solution solution, List<SuspendingMember> suspending, Diagnostic diagnostic) =>
        diagnostic.Severity is DiagnosticSeverity.Error && Inside(solution, suspending, diagnostic.Location);

    private static bool Inside(Solution solution, List<SuspendingMember> suspending, Location location) =>
        location.SourceTree is { } tree && Holds(suspending, solution.GetDocumentId(tree), location.SourceSpan);

    private static bool Holds(List<SuspendingMember> suspending, DocumentId? document, TextSpan span) =>
        document is not null && suspending.Exists(member => member.Document == document && member.Span.Contains(span));

    private static async Task<List<SuspendingMember>> SuspendingMembersAsync(
        Solution before,
        Solution after,
        IReadOnlyList<DocumentId> changed,
        CancellationToken cancellationToken)
    {
        List<SuspendingMember> suspending = [];

        foreach (var id in changed)
        {
            if (after.GetDocument(id) is { } edited)
                suspending.AddRange(await SuspendingAsync(before.GetDocument(id), edited, cancellationToken).ConfigureAwait(false));
        }

        return suspending;
    }

    private static async Task<IEnumerable<SuspendingMember>> SuspendingAsync(Document? old, Document edited, CancellationToken cancellationToken)
    {
        var root = await edited.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        var text = await edited.GetTextAsync(cancellationToken).ConfigureAwait(false);
        var spans = old is null
            ? [new TextSpan(0, text.Length)]
            : EditedSpans(await old.GetTextAsync(cancellationToken).ConfigureAwait(false), text);

        return root is null
            ? []
            : spans.SelectMany(span => Touched(root, span)).Where(Suspends).Distinct().Select(member => new SuspendingMember(edited.Id, member.Span));
    }

    private static IEnumerable<SyntaxNode> Touched(SyntaxNode root, TextSpan span) =>
        root.FindNode(span, getInnermostNodeForTie: true).AncestorsAndSelf().FirstOrDefault(IsMember) is { } member
            ? [member]
            : root.DescendantNodes(span).Where(IsMember);

    private static bool IsMember(SyntaxNode node) =>
        node is MemberDeclarationSyntax and not BaseTypeDeclarationSyntax and not BaseNamespaceDeclarationSyntax and not DelegateDeclarationSyntax;

    private static bool Suspends(SyntaxNode member) =>
        member.DescendantTokens().Any(static token => token.IsKind(SyntaxKind.AwaitKeyword) || token.IsKind(SyntaxKind.YieldKeyword));

    private readonly record struct SuspendingMember(DocumentId Document, TextSpan Span);
}
