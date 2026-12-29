namespace TerseSharp.Core;

public static partial class SymbolSearch
{
    public static async Task<string> NotedAsync(LoadedWorkspace workspace, SymbolSearchRequest[] unmatched, string answer, CancellationToken cancellationToken)
    {
        var noted = answer;

        foreach (var request in unmatched)
        {
            if (await InactiveReferences.SearchNoteAsync(workspace, Reach(workspace, request), cancellationToken).ConfigureAwait(false) is { } note)
                noted = noted + "\n" + note;
        }

        return noted;
    }

    private static InactiveReach Reach(LoadedWorkspace workspace, SymbolSearchRequest request)
    {
        var documents = Scoped(workspace, request.Scope).SelectMany(static project => project.Documents);
        var kept = request.Under is { Length: > 0 } under
            ? documents.Where(document => document.FilePath.AsSpan().StartsWith(under, PathBoundary.Comparison))
            : documents;

        return new(SimpleName(request.Query) is { Length: > 0 } name ? [name] : [], kept) { Partial = true, Under = request.Under };
    }

    internal static string SimpleName(ReadOnlySpan<char> query)
    {
        var end = query.IndexOfAny('(', '<');
        var name = end < 0 ? query : query[..end];

        return name[(name.LastIndexOf('.') + 1)..].Trim().ToString();
    }
}
