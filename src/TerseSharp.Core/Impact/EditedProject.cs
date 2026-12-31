using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal readonly record struct EditedProject(Project Before, Project After)
{
    public bool HasOtherInputs => After.GetChanges(Before) is var changes
        && (changes.GetAddedAdditionalDocuments().Any()
            || changes.GetChangedAdditionalDocuments().Any()
            || changes.GetRemovedAdditionalDocuments().Any()
            || changes.GetAddedAnalyzerConfigDocuments().Any()
            || changes.GetChangedAnalyzerConfigDocuments().Any()
            || changes.GetRemovedAnalyzerConfigDocuments().Any());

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

    public async Task<bool> HoldsErrorsAsync(IReadOnlyList<DocumentId> changed, CancellationToken cancellationToken)
    {
        if (await Before.CompiledAsync(cancellationToken).ConfigureAwait(false) is not { } compilation)
            return true;

        var trees = await TreesAsync(Before, changed, cancellationToken).ConfigureAwait(false);

        return TreeDiagnostics.Of(compilation, trees, cancellationToken).Any(static found => found.Severity is DiagnosticSeverity.Error);
    }
}
