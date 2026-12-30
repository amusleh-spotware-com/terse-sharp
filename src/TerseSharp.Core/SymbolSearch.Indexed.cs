using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FindSymbols;

namespace TerseSharp.Core;

public sealed record SymbolSearchRequest(string Query, string? Kind, string? Scope, int MaxResults)
{
    public bool FoldTests { get; init; }

    public string? InFile { get; init; }

    public string? Under { get; init; }

    public bool Indexed { get; init; }

    public bool WrittenOnly { get; init; }

    public int Ceiling => Math.Max(Math.Min(MaxResults, 1024) * 8, 256);

    public bool FoldsTests => FoldTests && Scope is not { Length: > 0 };

    public bool IsPlain => InFile is not { Length: > 0 } && Under is not { Length: > 0 } && !Query.Contains('.', StringComparison.Ordinal);
}

public static partial class SymbolSearch
{
    public static async Task<SymbolMatches> FindAsync(LoadedWorkspace workspace, SymbolSearchRequest request, CancellationToken cancellationToken)
    {
        var projects = Scoped(workspace, request.Scope);

        if (!request.Indexed && !request.WrittenOnly)
            return (await FoundAsync(workspace, request, projects, cancellationToken).ConfigureAwait(false)).Matches;

        var written = await LocatedAsync(workspace, request, Compiled(projects), cancellationToken).ConfigureAwait(false);

        if (request.WrittenOnly)
            return (await FoundAsync(workspace, request, Compiled(projects), cancellationToken).ConfigureAwait(false)).Matches;

        Project[] matched = [.. written.Matched];

        await workspace.Indexes.Generated.ReadAsync(workspace.Solution, matched, cancellationToken).ConfigureAwait(false);

        var found = await FoundAsync(workspace, request, matched.Union(Compiled(projects)), cancellationToken).ConfigureAwait(false);

        return found.Matches.Total + found.Matches.Withheld > 0
            ? found.Matches with { Ungenerated = await workspace.Indexes.Generated.UnreadAsync(found.Read, projects, cancellationToken).ConfigureAwait(false) }
            : (await FoundAsync(workspace, request, projects, cancellationToken).ConfigureAwait(false)).Matches;
    }

    private static Project[] Compiled(Project[] projects) => Array.FindAll(projects, static project => project.TryGetCompilation(out _));

    private static async Task<FoundMatches> FoundAsync(LoadedWorkspace workspace, SymbolSearchRequest request, IEnumerable<Project> read, CancellationToken cancellationToken)
    {
        var asked = await LocatedAsync(workspace, request, read, cancellationToken).ConfigureAwait(false);
        var matches = await BroadAsync(asked, cancellationToken).ConfigureAwait(false)
            ?? await FoldedAsync(asked, cancellationToken).ConfigureAwait(false)
            ?? await WholeAsync(asked, cancellationToken).ConfigureAwait(false);

        return new(matches, asked.Documents);
    }

    private readonly record struct FoundMatches(SymbolMatches Matches, NamedDocuments Read);

    private static async Task<AskedProjects> LocatedAsync(LoadedWorkspace workspace, SymbolSearchRequest request, IEnumerable<Project> read, CancellationToken cancellationToken)
    {
        var projects = Scoped(workspace, request.Scope);
        var documents = await workspace.Indexes.Generated.ReadAsync(workspace.Solution, read.Distinct(), cancellationToken).ConfigureAwait(false);
        var search = new DeclarationSearch(workspace.Indexes.Words.Written, documents, new NamePattern(request.Query));

        return new(search, projects, await WrittenLookup.EachAsync(search, projects, cancellationToken).ConfigureAwait(false), request) { Documents = documents };
    }

    public static string? UngeneratedNote(int projects) => projects is 0
        ? null
        : string.Create(CultureInfo.InvariantCulture, $"generators=not run in {projects} projects declaring no match by hand");

    private static async Task<SymbolMatches> WholeAsync(AskedProjects asked, CancellationToken cancellationToken)
    {
        var request = asked.Request;
        var found = await DeclaredAsync(asked, static _ => true, cancellationToken).ConfigureAwait(false);
        var narrowed = Narrowed(found, request.InFile, request.Under);
        var total = MatchCount(narrowed.Matches);
        var ranked = total > request.Ceiling ? Narrowed(await OrderedAsync(asked, cancellationToken).ConfigureAwait(false), request.InFile, request.Under).Matches : narrowed.Matches;

        return Summarize(ranked, total, request) with { Scoped = narrowed.Scoped };
    }

    private static async Task<Declaration[][]> DeclaredAsync(AskedProjects asked, Predicate<int> isBound, CancellationToken cancellationToken)
    {
        var found = new Declaration[asked.Projects.Length][];

        await Parallel.ForEachAsync(
            Enumerable.Range(0, found.Length),
            ParallelWork.Options(cancellationToken),
            async (index, token) => found[index] = isBound(index) ? await DeclaredAsync(asked, index, token).ConfigureAwait(false) : []).ConfigureAwait(false);

        return found;
    }

    private static async Task<Declaration[]> DeclaredAsync(AskedProjects asked, int index, CancellationToken cancellationToken) => Kept(
        asked.Projects[index],
        asked.Search.Covers(asked.Projects[index])
            ? await asked.Search.BoundAsync(asked.Projects[index], asked.Located[index], cancellationToken).ConfigureAwait(false)
            : await SymbolFinder.FindSourceDeclarationsWithPatternAsync(asked.Projects[index], asked.Request.Query, cancellationToken).ConfigureAwait(false),
        asked.Request.Kind);

    private static async Task<Declaration[][]> OrderedAsync(AskedProjects asked, CancellationToken cancellationToken)
    {
        List<Declaration[]> ordered = [];
        var window = 0;

        for (var index = 0; index < asked.Projects.Length && window <= asked.Request.Ceiling; index++)
        {
            ordered.Add(await OrderedAsync(asked, index, cancellationToken).ConfigureAwait(false));
            window += MatchCount(Narrowed([ordered[^1]], asked.Request.InFile, asked.Request.Under).Matches);
        }

        return [.. ordered];
    }

    private static async Task<Declaration[]> OrderedAsync(AskedProjects asked, int index, CancellationToken cancellationToken)
    {
        if (!asked.Search.Covers(asked.Projects[index]))
            return await DeclaredAsync(asked, index, cancellationToken).ConfigureAwait(false);

        return asked.Located[index].IsMatched
            ? Kept(asked.Projects[index], await asked.Search.OrderedAsync(asked.Projects[index], cancellationToken).ConfigureAwait(false), asked.Request.Kind)
            : [];
    }

    private static Declaration[] Kept(Project project, IEnumerable<ISymbol> found, string? kind)
    {
        var test = TestScope.IsTest(project);

        return [.. found.Where(candidate => SymbolKindFilter.Matches(candidate, kind)).Select(candidate => new Declaration(candidate, test))];
    }
}
