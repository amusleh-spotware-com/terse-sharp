using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public sealed partial class LoadedWorkspace
{
    internal void Drop(string full, DeletedFile? deleted)
    {
        lock (historyGate)
        {
            var isCompiled = Detached(full);

            if (deleted is not null)
                Remember(deleted, isCompiled);
            else
                Unrestorable(full);
        }
    }

    internal void DropTree(string directory, IReadOnlyList<string> files)
    {
        lock (historyGate)
        {
            foreach (var file in files)
                Detached(file);

            Unrestorable(directory);
        }
    }

    internal HistoryEntry[]? LatestDeletions()
    {
        lock (historyGate)
        {
            var from = history.FindLastIndex(static entry => entry.Deleted is null) + 1;

            return from < history.Count ? [.. history.Skip(from)] : null;
        }
    }

    private bool Detached(string full)
    {
        var held = workspace.CurrentSolution;
        DocumentId[] documents = [.. held.GetDocumentIdsWithFilePath(full).Where(held.ContainsDocument)];

        foreach (var id in documents)
            TakeRemoved(workspace, id);

        Solution = Solution.RemoveDocuments([.. Solution.GetDocumentIdsWithFilePath(full).Where(Solution.ContainsDocument)]);
        Announce(full, documents is not []);

        return documents is not [];
    }

    private void Announce(string full, bool isCompiled)
    {
        Sync.Disturb();
        Indexes.Noticed(full);

        if (isCompiled)
        {
            Sync.Settled(full);
            Sync.Bumped(ChangeKind.Code);
        }
        else
        {
            Sync.Notice(full);
        }

        Sync.Bumped(ChangeKind.Files);
    }

    private void Remember(DeletedFile deleted, bool isCompiled)
    {
        if (isCompiled && history is [.., var applied])
            history[^1] = applied with { Deleted = deleted };
        else
            Record(new([], []) { Deleted = deleted });
    }

    private void Unrestorable(string full)
    {
        history.Clear();
        dropped = "write_text deleted " + PositionFormat.Relative(Root, full) + ", which undo cannot bring back, so the changes before it stay too - restore what git tracks with write_text ref=HEAD";
    }

    private async Task<string> UndeletedAsync(HistoryEntry entry, DeletedFile deleted, CancellationToken cancellationToken)
    {
        var shown = PositionFormat.Relative(Root, deleted.FullPath);

        if (await deleted.IsTakenAsync(cancellationToken).ConfigureAwait(false))
            return "nothing was reverted - the last change deleted " + shown + ", and something else is at that path now; move it away and call undo_last_change again";

        await deleted.PutBackAsync(cancellationToken).ConfigureAwait(false);

        lock (historyGate)
        {
            writes.Wrote([deleted.FullPath]);
            Announce(deleted.FullPath, Reattached(entry.Documents));

            if (history is [.., var latest] && ReferenceEquals(latest, entry))
                history.RemoveAt(history.Count - 1);
        }

        return "reverted the last change\nrestored  " + shown + " - it had been deleted";
    }

    private bool Reattached(IReadOnlyList<DocumentRevision> revisions)
    {
        if (revisions.Count is 0 || !revisions.All(revision => Solution.ContainsProject(revision.Id.ProjectId)))
            return false;

        foreach (var revision in revisions)
        {
            if (!workspace.CurrentSolution.ContainsDocument(revision.Id))
                TakeAdded(workspace, FileDeletion.Described(revision));

            Solution = Restored(Solution, revision);
        }

        return true;
    }

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "OnDocumentRemoved")]
    private static extern void TakeRemoved(Workspace workspace, DocumentId id);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "OnDocumentAdded")]
    private static extern void TakeAdded(Workspace workspace, DocumentInfo document);
}
