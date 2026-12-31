using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

public sealed partial class LoadedWorkspace
{
    internal Func<Task>? BeforeApply { get; set; }

    internal async Task<bool> AbsorbAsync(Solution basis, Solution absorbed, Func<bool> current, CancellationToken cancellationToken)
    {
        Sync.Disturb();

        var texts = await ChangedTextsAsync(basis, absorbed, cancellationToken).ConfigureAwait(false);

        if (BeforeApply is { } racing)
            await racing().ConfigureAwait(false);

        lock (historyGate)
            return current() && !Superseded(basis, texts) && Absorbed(texts);
    }

    private bool Superseded(Solution basis, List<(DocumentId Id, SourceText Text)> texts)
    {
        if (ReferenceEquals(Solution, basis))
            return false;

        var moved = ChangedIds(basis, Solution).ToHashSet();

        return texts.Exists(entry => moved.Contains(entry.Id) && !Holds(entry.Id, entry.Text));
    }

    private bool Holds(DocumentId id, SourceText text) =>
        Solution.GetDocument(id) is { } document && document.TryGetText(out var held) && held.ContentEquals(text);

    private bool Absorbed(List<(DocumentId Id, SourceText Text)> texts)
    {
        var held = Solution;

        foreach (var (id, text) in texts)
        {
            if (workspace.CurrentSolution.ContainsDocument(id))
                TakeText(workspace, id, text, PreservationMode.PreserveValue);

            if (held.ContainsDocument(id))
                held = held.WithDocumentText(id, text);
        }

        writes.Wrote(ChangedPaths(Solution, held));
        Solution = held;

        return true;
    }

    internal void Adopt(DocumentId[] markup, SourceText text)
    {
        Sync.Disturb();

        lock (historyGate)
        {
            foreach (var id in markup)
            {
                if (workspace.CurrentSolution.ContainsAdditionalDocument(id))
                    TakeMarkup(workspace, id, text, PreservationMode.PreserveValue);

                if (Solution.ContainsAdditionalDocument(id))
                    Solution = Solution.WithAdditionalDocumentText(id, text);
            }
        }
    }

    private Solution WithAbsorbed(Solution forked, string[] edited)
    {
        foreach (var id in ChangedIds(Solution, forked))
        {
            if (Solution.GetDocument(id) is { FilePath: { } path } held && !edited.Contains(path, PathBoundary.Comparer) && held.TryGetText(out var text))
                forked = forked.WithDocumentText(id, text);
        }

        return MarkupFork.Unwritten(Solution, WithBirths(forked));
    }

    private static IEnumerable<DocumentId> ChangedIds(Solution before, Solution after) =>
        after.GetChanges(before).GetProjectChanges().SelectMany(static change => change.GetChangedDocuments());

    private static async Task<List<(DocumentId Id, SourceText Text)>> ChangedTextsAsync(Solution before, Solution after, CancellationToken cancellationToken)
    {
        var texts = new List<(DocumentId Id, SourceText Text)>();

        foreach (var id in ChangedIds(before, after))
            texts.Add((id, await after.GetDocument(id)!.GetTextAsync(cancellationToken).ConfigureAwait(false)));

        return texts;
    }

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "OnAdditionalDocumentTextChanged")]
    private static extern void TakeMarkup(Workspace workspace, DocumentId id, SourceText text, PreservationMode mode);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "OnDocumentTextChanged")]
    private static extern void TakeText(Workspace workspace, DocumentId id, SourceText text, PreservationMode mode);
}
