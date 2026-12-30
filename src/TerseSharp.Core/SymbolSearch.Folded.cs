using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public static partial class SymbolSearch
{
    private const int NamesPerSymbol = 4;

    private static async Task<SymbolMatches?> BroadAsync(AskedProjects asked, CancellationToken cancellationToken)
    {
        var request = asked.Request;

        if (!request.IsPlain || !asked.AreCovered || asked.Located.Sum(static located => located.Written.Length + located.Generated.Length) <= request.Ceiling)
            return null;

        var written = new WrittenCount[asked.Projects.Length];

        Parallel.For(0, written.Length, ParallelWork.Options(cancellationToken), index => written[index] = asked.Located[index].Count(request.Kind));

        if (written.Sum(static count => count.Least) <= request.Ceiling)
            return null;

        var counts = new int[written.Length];

        await Parallel.ForEachAsync(
            Enumerable.Range(0, counts.Length),
            ParallelWork.Options(cancellationToken),
            async (index, token) => counts[index] = await CountAsync(asked, index, written[index], token).ConfigureAwait(false)).ConfigureAwait(false);

        return Summarize(await FirstAsync(asked, counts, cancellationToken).ConfigureAwait(false), counts.Sum(), request);
    }

    private static async Task<Declaration[][]> FirstAsync(AskedProjects asked, int[] counts, CancellationToken cancellationToken)
    {
        var first = new Declaration[counts.Length][];
        var needed = Needed(counts, asked.Request.Ceiling);

        await Parallel.ForEachAsync(
            Enumerable.Range(0, counts.Length),
            ParallelWork.Options(cancellationToken),
            async (index, token) => first[index] = needed[index] > 0 ? await FirstAsync(asked, index, needed[index], token).ConfigureAwait(false) : []).ConfigureAwait(false);

        return first;
    }

    private static int[] Needed(int[] counts, int ceiling)
    {
        var needed = new int[counts.Length];
        var left = ceiling;

        for (var index = 0; index < counts.Length; index++)
        {
            needed[index] = Math.Min(counts[index], left);
            left -= needed[index];
        }

        return needed;
    }

    private static async Task<Declaration[]> FirstAsync(AskedProjects asked, int index, int needed, CancellationToken cancellationToken)
    {
        var project = asked.Projects[index];
        var first = Kept(project, await asked.Search.FirstAsync(project, (needed * NamesPerSymbol) + NamesPerSymbol, cancellationToken).ConfigureAwait(false), asked.Request.Kind);

        return first.Length >= needed ? first : await OrderedAsync(asked, index, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int> CountAsync(AskedProjects asked, int index, WrittenCount counted, CancellationToken cancellationToken)
    {
        var (project, located) = (asked.Projects[index], asked.Located[index]);

        if (!located.IsMatched)
            return 0;

        if (!project.TryGetCompilation(out var compilation))
            return (await DeclaredAsync(asked, index, cancellationToken).ConfigureAwait(false)).Length;

        var hidden = await asked.Search.ExplicitAsync(project, compilation, null, cancellationToken).ConfigureAwait(false);
        var unclear = counted.Unclear;

        return counted.Least - unclear.Length
            + unclear.SelectMany(static group => group).SelectMany(match => match.Declaration.Bound(compilation.GetSemanticModel(match.Declaration.Node.SyntaxTree), cancellationToken)).Distinct<ISymbol>(SymbolEqualityComparer.Default).Count()
            + hidden.Count(symbol => SymbolKindFilter.Matches(symbol, asked.Request.Kind));
    }

    private static async Task<SymbolMatches?> FoldedAsync(AskedProjects asked, CancellationToken cancellationToken)
    {
        var (_, projects, located, request) = asked;

        if (!request.FoldsTests || !request.IsPlain || !asked.AreCovered || Array.Exists(located, matches => matches.IsUncertain || matches.Count(request.Kind).Unclear is not []))
            return null;

        var isTest = Array.ConvertAll(projects, TestScope.IsTest);
        var sources = Keys(located.Where((_, index) => !isTest[index]), request.Kind);
        var withheld = Keys(located.Where((_, index) => isTest[index]), request.Kind);

        withheld.ExceptWith(sources);

        return sources.Count > 0 && withheld.Count > 0
            ? Summarize(await DeclaredAsync(asked, index => !isTest[index], cancellationToken).ConfigureAwait(false), 0, request) with { Withheld = withheld.Count }
            : null;
    }

    private static HashSet<string> Keys(IEnumerable<LocatedMatches> located, string? kind) =>
        [with(StringComparer.Ordinal), .. located.SelectMany(matches => matches.Keys(kind))];
}
