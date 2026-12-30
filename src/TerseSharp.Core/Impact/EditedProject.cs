using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal readonly record struct EditedProject(Project Before, Project After)
{
    public static async Task<SyntaxTree[]> TreesAsync(Project project, IReadOnlyList<DocumentId> documents, CancellationToken cancellationToken)
    {
        List<SyntaxTree> trees = [with(documents.Count)];

        foreach (var id in documents)
        {
            if (project.GetDocument(id) is { } document && await document.GetSyntaxTreeAsync(cancellationToken).ConfigureAwait(false) is { } tree)
                trees.Add(tree);
        }

        return [.. trees];
    }

    public async Task<SyntaxNode[]> BrokenAsync(IReadOnlyList<DocumentId> changed, CancellationToken cancellationToken)
    {
        if (await After.CompiledAsync(cancellationToken).ConfigureAwait(false) is not { } compilation)
            return [];

        var trees = await TreesAsync(After, changed, cancellationToken).ConfigureAwait(false);
        var errors = TreeDiagnostics.Of(compilation, trees, cancellationToken).Where(static found => found.Severity is DiagnosticSeverity.Error);

        return [.. errors.Select(error => error.Location.SourceTree?.GetRoot(cancellationToken).FindNode(error.Location.SourceSpan)).OfType<SyntaxNode>()];
    }

    public async Task<bool> HoldsErrorsAsync(IReadOnlyList<DocumentId> changed, CancellationToken cancellationToken)
    {
        if (await Before.CompiledAsync(cancellationToken).ConfigureAwait(false) is not { } compilation)
            return true;

        var trees = await TreesAsync(Before, changed, cancellationToken).ConfigureAwait(false);

        return TreeDiagnostics.Of(compilation, trees, cancellationToken).Any(static found => found.Severity is DiagnosticSeverity.Error);
    }
}
