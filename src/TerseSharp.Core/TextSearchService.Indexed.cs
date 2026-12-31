using System.Diagnostics;

namespace TerseSharp.Core;

public static partial class TextSearchService
{
    private readonly record struct SearchClock(long Started, long Chosen, int Files);

    private readonly record struct SearchGround(WorkspaceIndexes? Indexes, string Root, HalfScope? Half);

    public static Task<string> SearchAsync(LoadedWorkspace workspace, TextSearchRequest request, CancellationToken cancellationToken) =>
        SearchIndexedAsync(workspace.Indexes, workspace.Root, request, SearchHalf.Of(workspace.Solution, request.Half), cancellationToken);

    internal static Task<string> SearchIndexedAsync(
        WorkspaceIndexes indexes,
        string root,
        TextSearchRequest request,
        HalfScope? half,
        CancellationToken cancellationToken) =>
        SweptAsync(indexes.Paths, new(indexes, root, half), request, cancellationToken);

    public static Task<string> SearchUnderAsync(string root, TextSearchRequest request, CancellationToken cancellationToken) =>
        SweptAsync(() => PathIndex.Build(root), new(null, root, null), request, cancellationToken);

    private static async Task<string> SweptAsync(Func<PathIndex> listed, SearchGround ground, TextSearchRequest request, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var index = listed();
        var scoped = AbsoluteSearchScope.Rebased(request, ground.Root);
        var plan = SearchPlan.Of(scoped);
        var filter = PathFilter.For(ground.Root, AbsoluteSearchScope.Entries(scoped).AsSpan(), scoped.Exclude) with { Half = ground.Half, TextOnly = true };
        var files = PathSweep.Over(index, filter, cancellationToken);
        var chosen = Stopwatch.GetTimestamp();
        var scanned = await ProvenAsync(new(files, Proves: false), plan, ground.Indexes, cancellationToken).ConfigureAwait(false);

        return SearchAbsence.Noted(Answered(scanned, plan.Request, new(started, chosen, files.Length)), ground.Root, scoped, files.Length);
    }

    private static async Task<Result<SearchPart>> ProvenAsync(SearchSource source, SearchPlan plan, WorkspaceIndexes? indexes, CancellationToken cancellationToken)
    {
        if (indexes is { ProvesContent: true })
        {
            var proven = await EachAsync(source with { Proves = true, Watch = indexes.Watch() }, plan, cancellationToken).ConfigureAwait(false);

            if (indexes.ProvesContent)
                return proven;
        }

        return await EachAsync(source, plan, cancellationToken).ConfigureAwait(false);
    }

    private static string Answered(Result<SearchPart> scanned, TextSearchRequest request, SearchClock clock)
    {
        if (scanned.Error is { } failure)
            return failure.Render();

        var (files, perFile) = scanned.Value;
        var skipped = Array.FindIndex(perFile, file => file.Skipped > 0);
        var answer = Render(request, perFile, skipped < 0 ? null : files[skipped].RelativePath);

        return SearchTiming.Since(clock.Started, clock.Chosen, clock.Files).Appended(answer, SlowCall.After);
    }

    public static string FindFiles(
        LoadedWorkspace workspace,
        string glob,
        int maxResults,
        bool stamps,
        IReadOnlySet<string>? tracked = null,
        string? name = null,
        int depth = 0,
        bool chosen = false,
        string? exclude = null)
    {
        var paths = workspace.Indexes.Paths();

        return tracked is null || stamps || !Globbed(glob)
            ? ListedUnder(paths, workspace.Root, glob, maxResults, stamps, name, depth, chosen, tracked, exclude)
            : TrackedListings.Of(tracked, paths, new(glob, maxResults, name, depth, chosen, exclude), () => ListedUnder(paths, workspace.Root, glob, maxResults, stamps: false, name, depth, chosen, tracked, exclude));
    }

    private static string ListedUnder(PathIndex index, string root, string glob, int maxResults, bool stamps, string? name, int depth, bool chosen, IReadOnlySet<string>? tracked, string? exclude)
    {
        var filter = PathFilter.For(root, [glob], exclude) with { Name = name, Tracked = tracked };

        return Rendered([.. PathSweep.Over(index, filter)], glob, maxResults, stamps, name, depth, null, chosen, root, tracked is not null);
    }

    public static bool Selects(LoadedWorkspace workspace, IReadOnlyList<string> globs)
    {
        string[] relative = [.. globs.Select(glob => AbsoluteSearchScope.Relative(glob, workspace.Root))];
        var filter = PathFilter.For(workspace.Root, relative, null);

        foreach (ref readonly var path in workspace.Indexes.Paths().Paths)
        {
            if (filter.Keeps(path))
                return true;
        }

        return false;
    }
}
