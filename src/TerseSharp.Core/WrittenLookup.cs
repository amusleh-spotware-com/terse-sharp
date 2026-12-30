using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal readonly record struct Located(Document Document, WrittenDeclaration Declaration)
{
    public bool IsNamed(string name) => string.Equals(Declaration.Name, name, StringComparison.Ordinal);
}

internal sealed record LocatedMatches(Located[] Written, Located[] Generated, WrittenDeclaration[] Explicit)
{
    public static readonly LocatedMatches None = new([], [], []);

    public bool IsMatched { get; init; }

    public int Hidden { get; init; }

    public bool IsUncertain { get; init; }

    public IEnumerable<Located> Found => Written.Concat(Generated);

    public HashSet<string> Keys(string? kind) =>
        [with(StringComparer.Ordinal), .. OfKind(kind).Select(static match => WrittenKey.Of(match.Declaration))];

    public WrittenCount Count(string? kind)
    {
        var alone = 0;
        List<Located> shared = [];

        foreach (var match in OfKind(kind))
        {
            if (WrittenShape.IsAlone(match.Declaration.Node))
                alone++;
            else
                shared.Add(match);
        }

        return new(alone, [.. shared.GroupBy(static match => WrittenKey.Of(match.Declaration), StringComparer.Ordinal).Select(static group => group.ToArray())]);
    }

    private IEnumerable<Located> OfKind(string? kind) => string.IsNullOrWhiteSpace(kind) ? Found : Found.Where(match => WrittenShape.IsOfKind(match.Declaration.Node, kind));
}

internal readonly record struct WrittenCount(int Alone, Located[][] Shared)
{
    public int Least => Alone + Shared.Length;

    public Located[][] Unclear => Array.FindAll(Shared, static group => group.Length > 1 && !Array.TrueForAll(group, static match => WrittenShape.IsJoined(match.Declaration.Node)));
}

internal readonly record struct LookupBounds(int Window, int Names)
{
    private const int CeilingFactor = 8;

    public int Ceiling => Window * CeilingFactor;
}

internal readonly record struct QualifiedName(string Name, string? Qualifier);

internal sealed record NamedDeclarations(Located[] Exact, bool IsSaturated);

internal static class WrittenLookup
{
    public static async Task<NamedDeclarations?> OfAsync(LoadedWorkspace workspace, QualifiedName asked, LookupBounds bounds, CancellationToken cancellationToken)
    {
        Project[] projects = [.. workspace.Solution.Projects];
        var words = await workspace.Indexes.Words.OfAsync(workspace.Solution, cancellationToken).ConfigureAwait(false);
        var search = new DeclarationSearch(workspace.Indexes.Words.Written, words, new NamePattern(asked.Name));

        if (!Array.TrueForAll(projects, search.Covers))
            return null;

        var found = await EachAsync(search, projects, cancellationToken).ConfigureAwait(false);

        return new RankedNames(projects, found, bounds).Settled(asked);
    }

    public static async Task<LocatedMatches[]> EachAsync(DeclarationSearch search, Project[] projects, CancellationToken cancellationToken)
    {
        if (projects is not [{ Solution: var solution }, ..])
            return [];

        var key = search.Key(projects);

        return LocatedMemo.Find(solution, key) ?? LocatedMemo.Kept(solution, key, await SearchedAsync(search, projects, cancellationToken).ConfigureAwait(false));
    }

    private static async Task<LocatedMatches[]> SearchedAsync(DeclarationSearch search, Project[] projects, CancellationToken cancellationToken)
    {
        var found = new LocatedMatches[projects.Length];

        await Parallel.ForEachAsync(
            Enumerable.Range(0, projects.Length),
            ParallelWork.Options(cancellationToken),
            async (index, token) => found[index] = search.Covers(projects[index]) ? await search.LocatedAsync(projects[index], token).ConfigureAwait(false) : LocatedMatches.None).ConfigureAwait(false);

        return found;
    }
}
