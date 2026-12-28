using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

internal readonly record struct LinkedEdit(Solution Solution, DocumentId[] Changed);

internal static class LinkedEdits
{
    public static async Task<LinkedEdit> AlignedAsync(Solution before, Solution after, IReadOnlyList<DocumentId> changed, CancellationToken cancellationToken)
    {
        var aligned = after;
        List<DocumentId> covered = [.. changed];

        foreach (var path in changed.Select(id => before.GetDocument(id)?.FilePath).OfType<string>().Distinct(PathBoundary.Comparer))
        {
            var twins = Twins(before, after, path);

            if (twins.Length < 2 || await MergedAsync(before, after, twins, cancellationToken).ConfigureAwait(false) is not { } merged)
                continue;

            foreach (var twin in twins)
                aligned = aligned.WithDocumentText(twin, merged);

            covered.AddRange([.. twins.Except(covered)]);
        }

        return new(aligned, [.. covered]);
    }

    internal static DocumentId[] Twins(Solution before, Solution after, string path)
    {
        DocumentId[] twins = [.. before.GetDocumentIdsWithFilePath(path).Where(id => before.GetDocument(id) is not null)];

        return Array.TrueForAll(twins, id => after.GetDocument(id) is not null) ? twins : [];
    }

    private static async Task<SourceText?> MergedAsync(Solution before, Solution after, DocumentId[] twins, CancellationToken cancellationToken)
    {
        var originals = await TextsAsync(before, twins, cancellationToken).ConfigureAwait(false);
        var updated = await TextsAsync(after, twins, cancellationToken).ConfigureAwait(false);

        if (AllEqual(updated) || !AllEqual(originals))
            return null;

        List<TextChange[]> edits = [];

        foreach (var twin in twins)
            edits.Add([.. await after.GetDocument(twin)!.GetTextChangesAsync(before.GetDocument(twin)!, cancellationToken).ConfigureAwait(false)]);

        return Merged(originals[0], edits);
    }

    internal static async Task<SourceText[]> TextsAsync(Solution solution, DocumentId[] documents, CancellationToken cancellationToken)
    {
        var texts = new SourceText[documents.Length];

        for (var index = 0; index < documents.Length; index++)
            texts[index] = await solution.GetDocument(documents[index])!.GetTextAsync(cancellationToken).ConfigureAwait(false);

        return texts;
    }

    internal static bool AllEqual(SourceText[] texts) => Array.TrueForAll(texts, text => text.ContentEquals(texts[0]));

    internal static SourceText Merged(SourceText original, IReadOnlyList<TextChange[]> edits) =>
        original.WithChanges(Clusters(edits).Select(cluster => Resolved(original, cluster)));

    private static List<List<OwnedChange>> Clusters(IReadOnlyList<TextChange[]> edits)
    {
        var ordered = edits
            .SelectMany(static (changes, owner) => changes.Select(change => new OwnedChange(owner, change.Span, change.NewText ?? string.Empty)))
            .OrderBy(static change => change.Span.Start)
            .ThenBy(static change => change.Span.End);
        List<List<OwnedChange>> clusters = [];

        foreach (var change in ordered)
        {
            if (clusters is [.., var last] && Overlaps(Hull(last), change.Span))
                last.Add(change);
            else
                clusters.Add([change]);
        }

        return clusters;
    }

    private static bool Overlaps(TextSpan hull, TextSpan next) =>
        next.Start < hull.End || (hull.IsEmpty && next == hull);

    private static TextSpan Hull(List<OwnedChange> cluster) =>
        TextSpan.FromBounds(cluster[0].Span.Start, cluster.Max(static change => change.Span.End));

    private static TextChange Resolved(SourceText original, List<OwnedChange> cluster)
    {
        var hull = Hull(cluster);
        var owner = cluster.Min(static change => change.Owner);
        var changes = cluster
            .Where(change => change.Owner == owner)
            .Select(change => new TextChange(new TextSpan(change.Span.Start - hull.Start, change.Span.Length), change.Text));

        return new TextChange(hull, original.GetSubText(hull).WithChanges(changes).ToString());
    }

    private readonly record struct OwnedChange(int Owner, TextSpan Span, string Text);
}
