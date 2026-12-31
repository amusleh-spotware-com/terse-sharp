using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core.Impact;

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

        foreach (var members in suspending.GroupBy(static member => member.Document.ProjectId))
        {
            if (after.GetProject(members.Key) is { } project && await project.CompiledAsync(cancellationToken).ConfigureAwait(false) is { } compilation)
                errors.AddRange(await FreshAsync(before.GetProject(members.Key), new(compilation, [.. members]), diagnostic => Introduced(after, suspending, diagnostic) && !reported(diagnostic), cancellationToken).ConfigureAwait(false));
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
        var model = await edited.ModelAsync(cancellationToken).ConfigureAwait(false);
        var text = await edited.GetTextAsync(cancellationToken).ConfigureAwait(false);
        var spans = old is null
            ? [new TextSpan(0, text.Length)]
            : EditedSpans(await old.GetTextAsync(cancellationToken).ConfigureAwait(false), text);

        return root is null || model is null
            ? []
            : spans.SelectMany(span => Touched(root, span)).Where(Suspends).Distinct().Where(member => ByRefHazard.Carries(member, model)).Select(member => new SuspendingMember(edited.Id, member.Span, TypeOf(member, model)));
    }

    private static IEnumerable<SyntaxNode> Touched(SyntaxNode root, TextSpan span) =>
        root.FindNode(span, getInnermostNodeForTie: true).AncestorsAndSelf().FirstOrDefault(IsMember) is { } member
            ? [member]
            : root.DescendantNodes(span).Where(IsMember);

    private static bool IsMember(SyntaxNode node) =>
        node is MemberDeclarationSyntax and not BaseTypeDeclarationSyntax and not BaseNamespaceDeclarationSyntax and not DelegateDeclarationSyntax;

    private static bool Suspends(SyntaxNode member) =>
        member.DescendantTokens().Any(static token => token.IsKind(SyntaxKind.AwaitKeyword) || token.IsKind(SyntaxKind.YieldKeyword));

    private static INamedTypeSymbol? TypeOf(SyntaxNode member, SemanticModel model) =>
        member.FirstAncestorOrSelf<TypeDeclarationSyntax>(static type => type is not ExtensionBlockDeclarationSyntax) is { } type ? model.GetDeclaredSymbol(type) : null;

    private readonly record struct SuspendingMember(DocumentId Document, TextSpan Span, INamedTypeSymbol? Type);

    private readonly record struct SuspendingCode(Compilation Compilation, SuspendingMember[] Members)
    {
        public ImmutableArray<Diagnostic> Lowered(CancellationToken cancellationToken)
        {
            INamedTypeSymbol[] types = [.. Members.Select(static member => member.Type).OfType<INamedTypeSymbol>()];

            return types.Length == Members.Length && RoslynLowering.Diagnose(Compilation, new(types), cancellationToken) is { } found
                ? found
                : Compilation.Emit(Stream.Null, cancellationToken: cancellationToken).Diagnostics;
        }
    }

    private static async Task<IEnumerable<Diagnostic>> FreshAsync(Project? old, SuspendingCode code, Func<Diagnostic, bool> inScope, CancellationToken cancellationToken)
    {
        Diagnostic[] emitted = [.. code.Lowered(cancellationToken).Where(inScope)];
        SyntaxTree[] trees = [.. emitted.Select(static diagnostic => diagnostic.Location.SourceTree).OfType<SyntaxTree>().Distinct()];
        var compiled = TreeDiagnostics.Of(code.Compilation, trees, cancellationToken).Select(Placed).ToHashSet(StringComparer.Ordinal);
        Diagnostic[] candidates = [.. emitted.Where(diagnostic => !compiled.Contains(Placed(diagnostic)))];

        return candidates.Length is 0 || old is null ? candidates : Unmatched(candidates, await EmittedAsync(old, cancellationToken).ConfigureAwait(false));
    }

    private static async Task<List<string>> EmittedAsync(Project old, CancellationToken cancellationToken) =>
        await old.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is { } compilation
            ? [.. compilation.Emit(Stream.Null, cancellationToken: cancellationToken).Diagnostics.Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error).Select(Shape)]
            : [];

    private static List<Diagnostic> Unmatched(Diagnostic[] candidates, List<string> before)
    {
        List<Diagnostic> introduced = [];

        foreach (var candidate in candidates)
        {
            if (!before.Remove(Shape(candidate)))
                introduced.Add(candidate);
        }

        return introduced;
    }

    private static string Placed(Diagnostic diagnostic) =>
        string.Create(CultureInfo.InvariantCulture, $"{diagnostic.Id} {diagnostic.Location.SourceTree?.FilePath} {diagnostic.Location.SourceSpan.Start}");

    private static string Shape(Diagnostic diagnostic) =>
        string.Create(CultureInfo.InvariantCulture, $"{diagnostic.Id} {diagnostic.Location.SourceTree?.FilePath} {diagnostic.GetMessage(CultureInfo.InvariantCulture)}");
}
