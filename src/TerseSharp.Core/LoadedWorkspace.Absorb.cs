using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

public sealed partial class LoadedWorkspace
{
    internal Func<Task>? BeforeApply { get; set; }

    internal async Task<bool> AbsorbAsync(Solution solution, Func<bool> current, CancellationToken cancellationToken)
    {
        Sync.Disturb();

        var texts = await ChangedTextsAsync(Solution, solution, cancellationToken).ConfigureAwait(false);

        if (BeforeApply is { } racing)
            await racing().ConfigureAwait(false);

        lock (historyGate)
            return current() && Absorbed(solution, texts);
    }

    private bool Absorbed(Solution solution, List<(DocumentId Id, SourceText Text)> texts)
    {
        foreach (var (id, text) in texts)
        {
            if (workspace.CurrentSolution.ContainsDocument(id))
                TakeText(workspace, id, text, PreservationMode.PreserveValue);
        }

        writes.Wrote(ChangedPaths(Solution, solution));
        Solution = solution;

        return true;
    }

    private static async Task<List<(DocumentId Id, SourceText Text)>> ChangedTextsAsync(Solution before, Solution after, CancellationToken cancellationToken)
    {
        var texts = new List<(DocumentId Id, SourceText Text)>();

        foreach (var id in after.GetChanges(before).GetProjectChanges().SelectMany(static change => change.GetChangedDocuments()))
            texts.Add((id, await after.GetDocument(id)!.GetTextAsync(cancellationToken).ConfigureAwait(false)));

        return texts;
    }

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "OnDocumentTextChanged")]
    private static extern void TakeText(Workspace workspace, DocumentId id, SourceText text, PreservationMode mode);
}
