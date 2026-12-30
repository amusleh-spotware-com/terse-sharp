using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FindSymbols;

namespace TerseSharp.Core;

public sealed record SymbolSearchRequest(string Query, string? Kind, string? Scope, int MaxResults)
{
    public bool FoldTests { get; init; }

    public string? InFile { get; init; }

    public string? Under { get; init; }

    public bool Indexed { get; init; }

    public int Ceiling => Math.Max(Math.Min(MaxResults, 1024) * 8, 256);

    public bool FoldsTests => FoldTests && Scope is not { Length: > 0 };

    public bool IsPlain => InFile is not { Length: > 0 } && Under is not { Length: > 0 } && !Query.Contains('.', StringComparison.Ordinal);
}

public static partial class SymbolSearch
{
    public static async Task<SymbolMatches> FindAsync(LoadedWorkspace workspace, SymbolSearchRequest request, CancellationToken cancellationToken)
    {
        var words = await workspace.Indexes.Words.OfAsync(workspace.Solution, cancellationToken).ConfigureAwait(false);
        var search = new DeclarationSearch(workspace.Indexes.Words.Written, words, new NamePattern(request.Query));
        var projects = Scoped(workspace, request.Scope);
        var asked = new AskedProjects(search, projects, await WrittenLookup.EachAsync(search, projects, cancellationToken).ConfigureAwait(false), request);
        var matches = await BroadAsync(asked, cancellationToken).ConfigureAwait(false)
            ?? (await UngeneratedAsync(workspace.Indexes.Names, words, asked.Matched.Where(TestScope.IsTest), cancellationToken).ConfigureAwait(false) is 0 ? await FoldedAsync(asked, cancellationToken).ConfigureAwait(false) : null)
            ?? await WholeAsync(asked, cancellationToken).ConfigureAwait(false);

        return request.Indexed && matches.Total + matches.Withheld > 0
            ? matches with { Ungenerated = await UngeneratedAsync(workspace.Indexes.Names, words, asked.Unmatched, cancellationToken).ConfigureAwait(false) }
            : matches;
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

    private static async Task<int> UngeneratedAsync(DocumentIndex index, SolutionWords words, IEnumerable<Project> skipped, CancellationToken cancellationToken)
    {
        var prompts = words.Table.Named(GeneratorPrompt.Words);
        var ungenerated = 0;

        foreach (var project in skipped.Where(static project => project.Language is LanguageNames.CSharp && !project.TryGetCompilation(out _)))
            ungenerated += await index.GeneratesAsync(project, words.Holding(project.Id, prompts), cancellationToken).ConfigureAwait(false) ? 1 : 0;

        return ungenerated;
    }

    private static Declaration[] Kept(Project project, IEnumerable<ISymbol> found, string? kind)
    {
        var test = TestScope.IsTest(project);

        return [.. found.Where(candidate => SymbolKindFilter.Matches(candidate, kind)).Select(candidate => new Declaration(candidate, test))];
    }
}
