namespace TerseSharp.Server.Tools;

public sealed partial class GitTools
{
    private static readonly string[] ProbeCommand = ["--no-optional-locks", "status", "--porcelain=v2", "-z", "--branch", "--no-ahead-behind", "--no-renames", "--ignore-submodules=none"];

    internal static GitRead Skipped => new(Result.Ok(string.Empty), TimeSpan.Zero, TimeSpan.Zero);

    private static async Task<Listing> ProbedListingAsync(ListingQuery query, ListingShape shape, CancellationToken cancellationToken)
    {
        var probe = await ProbeAsync(query, cancellationToken).ConfigureAwait(false);
        var tracked = await TrackedReadAsync(query, probe, cancellationToken).ConfigureAwait(false);
        var untracked = tracked.Answer.IsOk ? await UntrackedReadAsync(query, probe, cancellationToken).ConfigureAwait(false) : tracked;

        return untracked.Answer.IsOk
            ? new Listing(await RenderAsync(tracked.Answer.Value ?? string.Empty, untracked.Answer.Value ?? string.Empty, shape.Exclude, query.Paths, shape.MaxResults, shape.Outside, query.Scope.Staged ? null : Steer(query.BaseRef, query.Paths), shape.Chosen, new ListingRoot(query.Root, query.BaseRef?.Contains("..", StringComparison.Ordinal) is not true), cancellationToken).ConfigureAwait(false), Timed(probe.Read, tracked, Skipped, untracked))
            : new Listing(untracked.Answer.Error!.Render(), default);
    }

    internal static GitTiming Timed(GitRead probe, GitRead numstat, GitRead status, GitRead untracked) =>
        new(TimeSpan.Zero, new GitWait(probe.Elapsed, probe.Queued + numstat.Queued + status.Queued + untracked.Queued), numstat.Elapsed, status.Elapsed, untracked.Elapsed);

    private static async Task<Probed> ProbeAsync(ListingQuery query, CancellationToken cancellationToken)
    {
        if (query.BaseRef is { Length: > 0 } || query.Scope.Staged)
            return new Probed(StatusProbe.Inconclusive, Skipped);

        var read = await GitRunner.ReadQueuedAsync(query.Root, [.. ProbeCommand, query.ListsUntracked ? "--untracked-files=all" : "--untracked-files=no", "--", .. query.Pathspecs], cancellationToken).ConfigureAwait(false);

        return new Probed(read.Answer.IsOk ? StatusProbe.Parse(read.Answer.Value) : StatusProbe.Inconclusive, read);
    }

    private static async Task<GitRead> TrackedReadAsync(ListingQuery query, Probed probe, CancellationToken cancellationToken)
    {
        if (!probe.Status.Tracked)
            return Skipped;

        return probe.Status.Conclusive
            ? await GitRunner.ReadQueuedAsync(query.Root, Arguments(query.Command, null, StatusPaths.Changed(probe.Read.Answer.Value) ?? query.Paths), cancellationToken).ConfigureAwait(false)
            : await GitMemo.ReadAsync(TreeQuestion(query.Root, query.Command, query.BaseRef, query.Paths, query.Tree), cancellationToken).ConfigureAwait(false);
    }

    private static GitQuestion TreeQuestion(string root, IReadOnlyList<string> command, string? baseRef, IReadOnlyList<string> paths, LoadedWorkspace? tree) =>
        new(root, Arguments(command, baseRef, paths)) { Reference = baseRef, Paths = paths, ReadsTree = true, Tree = tree };

    private static GitQuestion HistoryQuestion(GitQuestion asked, string? commit, string? baseRef, string? path)
    {
        var verb = asked.Arguments.First(static argument => !argument.StartsWith('-'));

        return asked with
        {
            Reference = commit is { Length: > 0 } ? commit : baseRef,
            Paths = path is { Length: > 0 } pathspec ? [pathspec] : [],
            ListsTags = verb is "for-each-ref",
            ReadsTree = verb is not ("log" or "for-each-ref") || asked.Arguments.Any(static argument => argument.StartsWith("-S", StringComparison.Ordinal)),
            Tree = verb is "describe" ? null : asked.Tree,
            IdLines = string.Empty,
        };
    }

    private static GitQuestion DiffQuestion(string root, IReadOnlyList<string> command, string? baseRef, IReadOnlyList<string> paths, LoadedWorkspace? tree)
    {
        var asked = TreeQuestion(root, command, baseRef, paths, tree);

        if (baseRef is not { Length: > 0 } || paths.Count > 0)
            return asked;

        var listing = new ListingQuery(root, baseRef, paths, new ChangeScope(command.Contains("--cached"), Untracked: true)).Command;

        return asked with
        {
            Narrowed = () => GitMemo.Known(TreeQuestion(root, listing, baseRef, paths, tree)) is { } known && StatusPaths.Listed(known) is { } changed
                ? Arguments(command, baseRef, changed)
                : null,
        };
    }

    private static async Task<GitRead> UntrackedReadAsync(ListingQuery query, Probed probe, CancellationToken cancellationToken)
    {
        if (!query.ListsUntracked || !probe.Status.Untracked)
            return Skipped;

        return probe.Status.Conclusive && Folder(query.Root) is { } folder && StatusPaths.Untracked(probe.Read.Answer.Value, folder) is { } listed
            ? new(Result.Ok(listed), TimeSpan.Zero, TimeSpan.Zero)
            : await GitRunner.ReadQueuedAsync(query.Root, [.. OthersCommand, .. query.Pathspecs], cancellationToken).ConfigureAwait(false);
    }

    private static string? Folder(string root) => GitPlace.TopOf(root) switch
    {
        null => null,
        var top when Path.GetRelativePath(top, root) is var relative and not "." => relative.Replace('\\', '/'),
        _ => string.Empty,
    };

    internal readonly record struct GitWait(TimeSpan Probe, TimeSpan Queue);

    private readonly record struct Probed(StatusProbe Status, GitRead Read);

    private readonly record struct ListingQuery(string Root, string? BaseRef, IReadOnlyList<string> Paths, ChangeScope Scope)
    {
        public LoadedWorkspace? Tree { get; init; }

        public string[] Command => [.. Scope.Command, "--raw", "--numstat"];

        public bool ListsUntracked => BaseRef is not { Length: > 0 } && !Scope.Staged && Scope.Untracked;

        public IReadOnlyList<string> Pathspecs => Paths.Count is 0 ? WholeTree : Paths;
    }

    private readonly record struct ListingShape(string? Exclude, int MaxResults, string? Outside, bool Chosen);

    private static int Windowed(string diff, int skipped, int maxLines, List<string> lines)
    {
        if (diff.Length is 0)
            return 0;

        var total = 0;
        var budget = FileService.MaxResponseCharacters;

        foreach (var line in diff.AsSpan().EnumerateLines())
        {
            total++;

            if (total > skipped && lines.Count < maxLines)
                budget = Spent(line, budget, lines);
        }

        return total;
    }

    private static int Spent(ReadOnlySpan<char> line, int budget, List<string> lines)
    {
        var left = Math.Max(-1, budget) - line.Length - 1;

        if (left >= 0 || lines.Count is 0)
            lines.Add(Inline(line));

        return left;
    }

    private static string Inline(ReadOnlySpan<char> line) => line.Length <= FileService.MaxResponseCharacters
        ? new string(line)
        : string.Create(
            CultureInfo.InvariantCulture,
            $"{line[..FileService.MaxResponseCharacters]}... (+{line.Length - FileService.MaxResponseCharacters} chars)");
}
