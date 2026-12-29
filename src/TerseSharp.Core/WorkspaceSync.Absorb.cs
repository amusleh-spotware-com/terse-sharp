using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public sealed partial class WorkspaceSync
{
    private readonly ConcurrentDictionary<string, byte> absorbing = new(StringComparer.OrdinalIgnoreCase);

    internal bool SavedOutside(string path)
    {
        var full = Path.GetFullPath(path);
        var saved = absorbing.ContainsKey(full) || HasMoved(full);

        if (saved)
            pending[full] = 0;

        return saved;
    }

    internal async Task StampUnseenAsync(IReadOnlyList<LoadedWorkspace.DocumentRevision> documents, CancellationToken cancellationToken)
    {
        foreach (var document in documents)
        {
            var full = Path.GetFullPath(document.FilePath);
            var stamp = FileStamp.Of(full);

            if (stamps.ContainsKey(full))
                continue;

            if (stamp != FileStamp.Missing && await IsHeldAsync(full, document, cancellationToken).ConfigureAwait(false))
                stamps.TryAdd(full, stamp);
            else
                pending[full] = 0;
        }
    }

    private static async Task<bool> IsHeldAsync(string path, LoadedWorkspace.DocumentRevision document, CancellationToken cancellationToken) =>
        string.Equals(await EncodedFile.TextAsync(path, cancellationToken).ConfigureAwait(false), document.Text.ToString(), StringComparison.Ordinal);

    private bool HasMoved(string path) =>
        stamps.TryGetValue(path, out var known) ? known != FileStamp.Of(path) : pending.ContainsKey(path);

    private async Task<List<string>> AbsorbAsync(LoadedWorkspace workspace, List<string> code, HashSet<ChangeKind> kinds, CancellationToken cancellationToken)
    {
        if (code.Count is 0 || Reloading)
            return [];

        try
        {
            var changed = new List<string>();
            var absorbed = await MergedAsync(workspace, code, changed, cancellationToken).ConfigureAwait(false);

            if (changed.Count > 0 && absorbed)
                kinds.Add(ChangeKind.Code);

            return absorbed ? changed : Requeued(changed);
        }
        finally
        {
            absorbing.Clear();
        }
    }

    private async Task<bool> MergedAsync(LoadedWorkspace workspace, List<string> code, List<string> changed, CancellationToken cancellationToken)
    {
        var basis = workspace.Solution;
        var updated = basis;

        foreach (var path in code)
            updated = await MergeAsync(updated, path, changed, cancellationToken).ConfigureAwait(false);

        return changed.Count is 0
            || (changed.All(Stable) && await workspace.AbsorbAsync(basis, updated, () => changed.All(Stable), cancellationToken).ConfigureAwait(false));
    }

    private Solution Stamped(string path, FileStamp stamp, Solution before, Solution merged)
    {
        if (!ReferenceEquals(merged, before))
            absorbing[path] = 0;

        if (FileStamp.Of(path) == stamp)
            stamps[path] = stamp;

        return merged;
    }

    private bool Stable(string path) =>
        stamps.TryGetValue(path, out var stamp) && stamp == FileStamp.Of(path);

    private List<string> Requeued(List<string> changed)
    {
        foreach (var path in changed)
            Requeue(path);

        return [];
    }

    private void Requeue(string path)
    {
        stamps.TryRemove(path, out _);
        pending[path] = 0;
    }
}
