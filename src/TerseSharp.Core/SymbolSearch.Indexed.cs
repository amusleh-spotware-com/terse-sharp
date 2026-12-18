using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FindSymbols;

namespace TerseSharp.Core;

public sealed record SymbolSearchRequest(string Query, string? Kind, string? Scope, int MaxResults)
{
    public bool FoldTests { get; init; }

    public string? InFile { get; init; }

    public string? Under { get; init; }

    public bool Indexed { get; init; }
}

public static partial class SymbolSearch
{
    public static async Task<SymbolMatches> FindAsync(LoadedWorkspace workspace, SymbolSearchRequest request, CancellationToken cancellationToken)
    {
        var ceiling = Math.Max(Math.Min(request.MaxResults, 1024) * 8, 256);
        var projects = Scoped(workspace, request.Scope);
        var (perProject, ungenerated) = request.Indexed
            ? await IndexedAsync(projects, request, cancellationToken).ConfigureAwait(false)
            : (await SearchedAsync(projects, request, cancellationToken).ConfigureAwait(false), 0);
        var narrowed = Narrowed(perProject, request.InFile, request.Under);
        var matches = Summarize(narrowed.Matches, ceiling, request.MaxResults, request.FoldTests && request.Scope is not { Length: > 0 });

        return matches with { Scoped = narrowed.Scoped, Ungenerated = ungenerated };
    }

    public static string? UngeneratedNote(int projects) => projects is 0
        ? null
        : string.Create(CultureInfo.InvariantCulture, $"generators=not run in {projects} projects declaring no match by hand");

    private static async Task<(Identified[][] Found, int Ungenerated)> IndexedAsync(Project[] scoped, SymbolSearchRequest request, CancellationToken cancellationToken)
    {
        var partition = await DeclaredNameIndex.PartitionAsync(scoped, request.Query, cancellationToken).ConfigureAwait(false);
        var found = await SearchedAsync(partition.Searched, request, cancellationToken).ConfigureAwait(false);
        Project[] generating = [.. partition.Skipped.Where(project => project.AnalyzerReferences.Count > 0)];

        if (generating.Length is 0 || Array.Exists(found, matches => matches.Length > 0))
            return (found, generating.Length);

        var generated = await SearchedAsync(generating, request, cancellationToken).ConfigureAwait(false);

        return ([.. found, .. generated], 0);
    }

    private static async Task<Identified[][]> SearchedAsync(Project[] projects, SymbolSearchRequest request, CancellationToken cancellationToken)
    {
        var perProject = new Identified[projects.Length][];

        await Parallel.ForEachAsync(
            Enumerable.Range(0, projects.Length),
            ParallelWork.Options(cancellationToken),
            async (index, token) =>
            {
                var matches = await SymbolFinder
                    .FindSourceDeclarationsWithPatternAsync(projects[index], request.Query, token)
                    .ConfigureAwait(false);
                var test = TestScope.Of(projects[index]) is "test";

                perProject[index] = [.. matches
                    .Where(candidate => SymbolKindFilter.Matches(candidate, request.Kind))
                    .Select(candidate => new Identified(candidate, SymbolId.From(candidate).Value, test))];
            }).ConfigureAwait(false);

        return perProject;
    }
}
