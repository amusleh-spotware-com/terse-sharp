using System.Buffers;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Text;
using ModelContextProtocol.Server;

namespace TerseSharp.Server.Tools;

[McpServerToolType]
public sealed class GitTools(ToolContext context, ListingMemo listings)
{
    private const string EndOfOptions = "--end-of-options";
    private const int MaxDiffLines = 3000;
    private const string UntrackedOnDisk = "D (untracked on disk)";

    [McpServerTool(Name = "changed_files", ReadOnly = true)]
    [Description("Replaces Bash git status and git diff --stat and git diff --cached --name-only. One line per changed file - path, added and deleted line counts, and the status letter - so the end-of-task review costs a listing instead of a diff. Empty baseRef compares the working tree against HEAD and includes untracked files; staged=true answers the INDEX instead and untracked=false drops the files git does not track. path= scopes the listing to one path or pathspec, and paths=[...] to up to 10, OR-ed, in ONE listing. Replaces one call per path. exclude= drops the paths a path= cannot leave out - another session's notes on a shared tree, a scratch folder, an agent worktree. A listing carrying both kinds says how many of each it counted, and one carrying tracked changes ends with the diff_symbols call that maps them onto declarations (unscoped: on the first such answer only). root= answers about any absolute directory instead of the loaded workspace - a sibling worktree or another repository, tagged outside-workspace - so no second load_workspace is needed. A byte-identical repeat with no watcher event and no git state change since replays the previous listing plus an UNCHANGED marker instead of re-shelling to git.")]
    public Task<string> ChangedFiles(
        [Description("Commit, branch or range to compare against, e.g. main or HEAD~3. Empty compares the working tree against HEAD.")] string? baseRef = null,
        [Description("Limit to one path or pathspec, e.g. src or src/**/*.cs.")] string? path = null,
        [Description("Max results (200).")] int maxResults = 0,
        [Description("Workspace or worktree name.")] string? workspace = null,
        [Description("Glob of paths to drop after path= has selected them, e.g. .research/** or **/*.md. Dropped files are not counted.")] string? exclude = null,
        [Description("Absolute directory to answer about instead of the loaded workspace, e.g. a sibling worktree. The answer is tagged outside-workspace.")] string? root = null,
        [Description("List what is STAGED - the index against HEAD, or against baseRef. Untracked files are never listed. Default false.")] bool staged = false,
        [Description("Include files git does not track. Default true; false answers tracked changes only, which is what git status --untracked-files=no asks.")] bool untracked = true,
        [Description("Ignore whitespace, git diff -w: a file whose only change is whitespace or line endings is not listed. Default false.")] bool ignoreWhitespace = false,
        [Description("Several paths or pathspecs listed in one answer, at most 10, OR-ed. Combines with path, which is taken first; a blank entry and an 11th entry are refused by name rather than dropped.")] string?[]? paths = null,
        CancellationToken cancellationToken = default)
    {
        var combined = paths is { Length: > 0 } || path is { Length: > 0 }
            ? PluralPaths.Combine(path, paths, "paths")
            : Result.Ok(ImmutableArray<string>.Empty);

        if (!combined.IsOk)
            return Task.FromResult(combined.Error!.Render());

        var scoped = combined.Value;
        var hint = path ?? (scoped.IsDefaultOrEmpty ? null : scoped[0]);
        var cap = NavigationTools.Cap(maxResults, 200);
        var scope = new ChangeScope(staged, untracked, ignoreWhitespace);
        var chosen = maxResults > 0;

        return root is { Length: > 0 }
            ? OutsideAsync(root, full => ListAsync(full, baseRef, scoped, exclude, cap, full, scope, chosen, cancellationToken))
            : context.WithRootAsync(
                workspace,
                early => ListAsync(early, baseRef is { Length: > 0 } ? baseRef : null, scoped, exclude, cap, null, scope, chosen, cancellationToken),
                () => context.WithWorkingWorkspaceAsync(
                    workspace,
                    hint,
                    loaded => baseRef is { Length: > 0 }
                        ? ListAsync(loaded.Root, baseRef, scoped, exclude, cap, null, scope, chosen, cancellationToken)
                        : ListMemoizedAsync(loaded, scoped, exclude, cap, scope, chosen, cancellationToken)));
    }

    [McpServerTool(Name = "diff_symbols", ReadOnly = true)]
    [Description("Replaces Bash git diff. Maps every changed hunk onto the declaration that contains it and answers with symbol ids you can feed straight to get_symbol_source - EXACT when a hunk sits inside one declaration, HEURISTIC with the raw line range when it does not. Use this to decide what to review, then read only the bodies you need. paths=[...] maps up to 10 pathspecs. Replaces one call per path. Unlike changed_files and diff_text it takes no root=: mapping a hunk to a declaration needs the Roslyn compilation, which only a loaded workspace has.")]
    public Task<string> DiffSymbols(
        [Description("Commit, branch or range to compare against. Empty compares the working tree against HEAD, so a staged change still maps - pass staged=true for the index alone against HEAD.")] string? baseRef = null,
        [Description("Map the INDEX instead of the working tree - git diff --cached. Default false.")] bool staged = false,
        [Description("Limit to one path or pathspec.")] string? path = null,
        [Description("Max results (200).")] int maxResults = 0,
        [Description("Workspace or worktree name.")] string? workspace = null,
        [Description("Not supported here: mapping a hunk to a declaration needs the directory loaded. Pass it to changed_files or diff_text.")] string? root = null,
        [Description("Up to 10 pathspecs, OR-ed; path is taken first.")] string?[]? paths = null,
        CancellationToken cancellationToken = default)
    {
        if (root is { Length: > 0 })
        {
            return Task.FromResult(Errors.Invalid(
                "diff_symbols cannot answer about a directory that is not loaded - mapping a hunk onto a declaration needs its Roslyn compilation",
                "use changed_files root= or diff_text root= for an unloaded directory, or load_workspace it and drop root=").Render());
        }

        var combined = paths is { Length: > 0 } || path is { Length: > 0 }
            ? PluralPaths.Combine(path, paths, "paths")
            : Result.Ok(ImmutableArray<string>.Empty);

        if (!combined.IsOk)
            return Task.FromResult(combined.Error!.Render());

        var scoped = combined.Value;

        return context.WithWorkspaceAsync(
            workspace,
            path ?? (scoped.IsDefaultOrEmpty ? null : scoped[0]),
            loaded => SymbolsAsync(loaded, baseRef, scoped, NavigationTools.Cap(maxResults, 200), staged, cancellationToken),
            cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "diff_text", ReadOnly = true)]
    [Description("Replaces Bash git diff. The raw unified diff, workspace-relative, for the hunk text a symbol read cannot show: whitespace, a non-.cs file, a pure deletion, and every hunk diff_symbols could only map HEURISTIC. Pass paths to diff up to 10 files in ONE call. Replaces one call per file: every entry is handed to the same git invocation as its own pathspec, so the answer is one unified diff already labelled per file. It costs about one line of response per changed line, so bound it: path= and paths= scope it and maxLines= caps it at 3000 by default. A clipped answer is labelled INCOMPLETE and names the skipLines= that returns the rest without re-paying the lines you already have. root= answers about any absolute directory instead of the loaded workspace - a sibling worktree or another repository, tagged outside-workspace. diff_symbols first when the question is which declarations changed - it answers that in one line each.")]
    public Task<string> DiffText(
    [Description("Commit, branch or range to compare against. Empty compares the working tree against HEAD, so a staged change still reads - pass staged=true for the index alone against HEAD.")] string? baseRef = null,
    [Description("Answer the INDEX instead of the working tree - git diff --cached. Default false.")] bool staged = false,
    [Description("Limit to one path or pathspec; the cheapest way to bound the response.")] string? path = null,
    [Description("Several paths or pathspecs answered in one diff, at most 10. Replaces one call per file. Combines with path, which is taken first; a blank entry and an 11th entry are refused by name rather than dropped.")] string?[]? paths = null,
    [Description("Max diff lines returned (3000). A clipped answer is labelled INCOMPLETE and names the skipLines= that continues it.")] int maxLines = 0,
    [Description("Workspace or worktree name.")] string? workspace = null,
    [Description("Absolute directory to answer about instead of the loaded workspace, e.g. a sibling worktree. The answer is tagged outside-workspace.")] string? root = null,
    [Description("Skip the first N diff lines - the continuation an INCOMPLETE answer names, so the rest never re-pays the prefix. Default 0.")] int skipLines = 0,
    [Description("Ignore whitespace, git diff -w: a whitespace-only or line-ending-only change produces no hunk, so 0 lines proves the change is whitespace alone. Default false.")] bool ignoreWhitespace = false,
    [Description("Context lines around each hunk, git diff -U<n>; 0 gives the -U0 hunks a patch filter needs. Default -1 keeps git's 3.")] int unified = -1,
    CancellationToken cancellationToken = default)
    {
        var combined = paths is { Length: > 0 } || path is { Length: > 0 }
            ? PluralPaths.Combine(path, paths, "paths")
            : Result.Ok(ImmutableArray<string>.Empty);

        if (!combined.IsOk)
            return Task.FromResult(combined.Error!.Render());

        var shaped = DiffShape.From(staged, ignoreWhitespace, unified);

        if (!shaped.IsOk)
            return Task.FromResult(shaped.Error!.Render());

        var scoped = combined.Value;
        var hint = path ?? (scoped.IsDefaultOrEmpty ? null : scoped[0]);
        var shape = shaped.Value;

        return root is { Length: > 0 }
            ? OutsideAsync(root, full => TextAsync(full, baseRef, scoped, NavigationTools.Cap(maxLines, MaxDiffLines), full, shape, skipLines, cancellationToken))
            : context.WithRootAsync(
                workspace,
                early => TextAsync(early, baseRef, scoped, NavigationTools.Cap(maxLines, MaxDiffLines), null, shape, skipLines, cancellationToken),
                () => context.WithWorkingWorkspaceAsync(
                    workspace,
                    hint,
                    loaded => TextAsync(loaded.Root, baseRef, scoped, NavigationTools.Cap(maxLines, MaxDiffLines), null, shape, skipLines, cancellationToken)));
    }

    private async Task<string> ListAsync(
            string root,
            string? baseRef,
            IReadOnlyList<string> paths,
            string? exclude,
            int maxResults,
            string? outside,
            ChangeScope scope,
            bool chosen,
            CancellationToken cancellationToken)
    {
        var listing = await ListTimedAsync(root, baseRef, paths, exclude, maxResults, outside, scope, chosen, cancellationToken).ConfigureAwait(false);

        return listing.Timing.Appended(listing.Text, listings.SlowAfter);
    }

    private static async Task<Listing> ListTimedAsync(
        string root,
        string? baseRef,
        IReadOnlyList<string> paths,
        string? exclude,
        int maxResults,
        string? outside,
        ChangeScope scope,
        bool chosen,
        CancellationToken cancellationToken)
    {
        var command = scope.Command;
        var started = Stopwatch.GetTimestamp();
        var numstat = await GitRunner.ReadAsync(root, Arguments([.. command, "--numstat"], baseRef, paths), cancellationToken).ConfigureAwait(false);
        var numstatDone = Stopwatch.GetTimestamp();
        var status = numstat.IsOk ? await GitRunner.ReadAsync(root, Arguments([.. command, "--name-status"], baseRef, paths), cancellationToken).ConfigureAwait(false) : numstat;
        var statusDone = Stopwatch.GetTimestamp();
        var untracked = status.IsOk ? await UntrackedAsync(root, baseRef, paths, scope, cancellationToken).ConfigureAwait(false) : status;
        var timing = new GitTiming(TimeSpan.Zero, Stopwatch.GetElapsedTime(started, numstatDone), Stopwatch.GetElapsedTime(numstatDone, statusDone), Stopwatch.GetElapsedTime(statusDone));

        return untracked.IsOk
            ? new Listing(await RenderAsync(numstat.Value!, status.Value!, untracked.Value!, exclude, paths, maxResults, outside, scope.Staged ? null : Steer(baseRef, paths), chosen, new ListingRoot(root, baseRef?.Contains("..", StringComparison.Ordinal) is not true), cancellationToken).ConfigureAwait(false), timing)
            : new Listing(untracked.Error!.Render(), default);
    }

    private static async Task<Result<string>> UntrackedAsync(string root, string? baseRef, IReadOnlyList<string> paths, ChangeScope scope, CancellationToken cancellationToken) =>
        baseRef is { Length: > 0 } || scope.Staged || !scope.Untracked
            ? Result.Ok(string.Empty)
            : await GitRunner.ReadAsync(root, [.. OthersCommand, .. (paths.Count is 0 ? WholeTree : paths)], cancellationToken).ConfigureAwait(false);

    private readonly record struct Listing(string Text, GitTiming Timing);

    internal readonly record struct GitTiming(TimeSpan Stamp, TimeSpan NumStat, TimeSpan NameStatus, TimeSpan LsFiles)
    {
        public TimeSpan Total => Stamp + NumStat + NameStatus + LsFiles;

        public string Appended(string response, TimeSpan slowAfter) => Total > slowAfter
            ? string.Create(CultureInfo.InvariantCulture, $"{response}\ntiming stamp={WholeMilliseconds(Stamp)} numstat={WholeMilliseconds(NumStat)} name-status={WholeMilliseconds(NameStatus)} ls-files={WholeMilliseconds(LsFiles)}")
            : response;

        private static long WholeMilliseconds(TimeSpan span) => (long)span.TotalMilliseconds;
    }

    private static async Task<string> RenderAsync(
                string numstat,
                string nameStatus,
                string untracked,
                string? exclude,
                IReadOnlyList<string> paths,
                int maxResults,
                string? outside,
                string? steer,
                bool chosen,
                ListingRoot root,
                CancellationToken cancellationToken)
    {
        var excluded = Excluded(exclude);
        var listed = Lines(Tracked(numstat, nameStatus, excluded, root), untracked, excluded, paths);

        await CountUntrackedAsync(root.Path, listed.Rows, listed.Tracked, cancellationToken).ConfigureAwait(false);

        var response = new ResponseBuilder("changed_files", string.Empty).Chosen(chosen);
        var capped = chosen ? ResultCap.Shown(listed.Rows.Count, maxResults) : ResultCap.Whole(listed.Rows.Count, maxResults);
        var shown = (chosen ? listed.Rows.Capped(maxResults) : listed.Rows.CappedWhole(maxResults)).ToArray();

        response.Summary(
            capped < listed.Rows.Count ? Covered(shown) : listed.Files,
            listed.Files,
            "files",
            "path=, exclude=, baseRef= or maxResults=");

        if (listed.Files is 0 && FirstUnmatched(root.Path, paths) is { } unmatched)
            response.Note(unmatched);

        if (listed.Tracked > 0 && listed.Files > listed.Tracked)
            response.Note(string.Create(CultureInfo.InvariantCulture, $"tracked={listed.Tracked} untracked={listed.Files - listed.Tracked} - untracked=false or exclude= drops what path= cannot"));

        if (Array.Exists(shown, Folded))
            response.Note("a /** row folds the untracked files of ONE directory - pass path=<that directory> to list what it covers, one level at a time");

        if (outside is { Length: > 0 })
            response.Note("outside-workspace  " + outside);

        foreach (var line in shown)
            response.Line(line);

        if (outside is not { Length: > 0 } && listed.Tracked > 0 && steer is { Length: > 0 })
            Steered(response, steer);

        if (outside is not { Length: > 0 } && ArgumentLine.Paths(shown.Where(row => !Folded(row))) is { } batch)
            response.Note(batch);

        return response.ToString();
    }

    private static string Counted(int value) => value < 0 ? "?" : value.ToString(CultureInfo.InvariantCulture);

    private static async Task<string> SymbolsAsync(
        LoadedWorkspace workspace,
        string? baseRef,
        IReadOnlyList<string> paths,
        int maxResults,
        bool staged,
        CancellationToken cancellationToken)
    {
        string[] command = staged ? ["diff", "--cached", "--unified=0", "--no-color"] : ["diff", "--unified=0", "--no-color"];

        var diff = await GitRunner.ReadAsync(
            workspace.Root,
            Arguments(command, baseRef, paths),
            cancellationToken).ConfigureAwait(false);

        return diff.IsOk
            ? await DiffSymbolService.MapAsync(workspace, diff.Value!, maxResults, cancellationToken).ConfigureAwait(false)
            : diff.Error!.Render();
    }

    private static async Task<string> TextAsync(
            string root,
            string? baseRef,
            IReadOnlyList<string> paths,
            int maxLines,
            string? outside,
            DiffShape shape,
            int skipLines,
            CancellationToken cancellationToken)
    {
        var diff = await GitRunner.ReadAsync(
        root,
        Arguments(shape.Command, baseRef, paths),
        cancellationToken).ConfigureAwait(false);

        if (!diff.IsOk)
            return diff.Error!.Render();

        var untracked = await UntrackedDiffAsync(root, baseRef, paths, shape, cancellationToken).ConfigureAwait(false);
        var skipped = Math.Max(0, skipLines);
        var lines = new List<string>(Math.Min(maxLines, 512));
        var total = Windowed(untracked.Length is 0 ? diff.Value! : diff.Value! + untracked, skipped, maxLines, lines);
        var response = new ResponseBuilder("diff_text", paths.Count is 0 ? string.Empty : string.Join(" ", paths));

        response.Summary(
            lines.Count,
            skipped is 0 ? total : lines.Count,
            "lines",
            string.Create(CultureInfo.InvariantCulture, $"path=, paths=, or continue with skipLines={skipped + lines.Count}"));

        if (skipped > 0)
            response.Note(string.Create(CultureInfo.InvariantCulture, $"window starts after skipLines={skipped} of {total} diff lines"));

        if (outside is { Length: > 0 })
            response.Note("outside-workspace  " + outside);

        foreach (var line in lines)
            response.Line(line);

        if (skipped + lines.Count < total)
        {
            response.Note(string.Create(
                CultureInfo.InvariantCulture,
                $"INCOMPLETE - {skipped + lines.Count} of {total} diff lines seen; next: skipLines={skipped + lines.Count} maxLines={maxLines} returns the rest without re-paying these lines"));
        }

        return response.ToString();
    }

    private static int Windowed(string diff, int skipped, int maxLines, List<string> lines)
    {
        if (diff.Length is 0)
            return 0;

        var total = 0;

        foreach (var line in diff.AsSpan().EnumerateLines())
        {
            total++;

            if (total > skipped && lines.Count < maxLines)
                lines.Add(new string(line));
        }

        return total;
    }

    private static string[] Arguments(IReadOnlyList<string> command, string? baseRef, string? path) =>
    Arguments(command, baseRef, path is { Length: > 0 } pathspec ? [pathspec] : []);

    private static string[] Arguments(IReadOnlyList<string> command, string? baseRef, IReadOnlyList<string> paths)
    {
        var arguments = new List<string>(command.Count + 7 + paths.Count) { "--no-optional-locks" };

        arguments.AddRange(command);
        arguments.AddRange(["--no-renames", "--no-ext-diff", "--relative", EndOfOptions]);
        arguments.Add(baseRef is { Length: > 0 } reference ? reference : "HEAD");
        arguments.Add("--");

        if (paths.Count is 0)
            arguments.Add(".");
        else
            arguments.AddRange(paths);

        return [.. arguments];
    }

    private static FileGlob? Excluded(string? exclude) =>
        exclude is { Length: > 0 } glob ? FileGlob.Compile(glob) : null;

    private static bool Dropped(FileGlob? exclude, ReadOnlySpan<char> path) =>
        exclude is { } matcher && matcher.MatchesRelative(path);

    private static string Described(ChangedFile file, IReadOnlyDictionary<string, string> statuses, ListingRoot root)
    {
        var status = statuses.GetValueOrDefault(file.Path, "M");
        var shown = status is "D" && root.LabelsUntracked && OnDiskAsNamed(root.Path, file.Path) ? UntrackedOnDisk : status;

        return string.Create(CultureInfo.InvariantCulture, $"{file.Path}  +{Counted(file.Added)} -{Counted(file.Deleted)}  {shown}");
    }

    private static bool OnDiskAsNamed(string root, string relative)
    {
        var full = Path.Join(root, relative);
        var name = Path.GetFileName(full);

        return File.Exists(full)
            && Path.GetDirectoryName(full) is { } directory
            && Directory.EnumerateFiles(directory, name).Any(found => Path.GetFileName(found.AsSpan()).SequenceEqual(name));
    }

    private readonly record struct ListingRoot(string Path, bool LabelsUntracked);

    private static Listed Lines(List<string> rows, string untracked, FileGlob? exclude, IReadOnlyList<string> paths)
    {
        var tracked = rows.Count;
        var kept = Kept(untracked, exclude);

        Untracked(kept, rows, paths);

        return new Listed(rows, tracked + kept.Count, tracked);
    }

    private static List<string> Tracked(string numstat, string nameStatus, FileGlob? exclude, ListingRoot root)
    {
        var statuses = DiffParser.NameStatus(nameStatus);
        var files = DiffParser.NumStat(numstat);
        var rows = new List<string>(files.Count + 8);

        foreach (var file in files)
        {
            if (!Dropped(exclude, file.Path))
                rows.Add(Described(file, statuses, root));
        }

        return rows;
    }

    private static Result<string> Outside(string root)
    {
        if (!Path.IsPathFullyQualified(root))
        {
            return Result.Fail<string>(Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"root '{root}' is not an absolute path"),
                "pass an absolute directory, or drop root= to answer about the loaded workspace"));
        }

        var full = Path.GetFullPath(root);

        return Directory.Exists(full) ? Result.Ok(full) : Result.Fail<string>(MissingDirectory.Refused(root));
    }

    private static Task<string> OutsideAsync(string root, Func<string, Task<string>> action)
    {
        var resolved = Outside(root);

        return resolved.IsOk ? action(resolved.Value!) : Task.FromResult(resolved.Error!.Render());
    }

    [McpServerTool(Name = "history", ReadOnly = true)]
    [Description("Replaces Bash git log and git show --stat and git tag --list and git describe and git ls-remote --tags. Commits touching a path, one line each - short sha, author date, author, subject - workspace-relative and oneline by default. baseRef takes a commit, a branch or a range such as v0.32.0..HEAD; contains= is git's pickaxe, listing only the commits whose diff added or removed that literal; message= greps subject and body. commit= answers one commit instead - its subject and one line per file with added and deleted counts - and is refused beside baseRef=, contains= or message= rather than ignoring them. tags=true answers the repository's tags instead, newest first, one line each with the commit it names, and remote=true merges origin's tags into it, tagging every row local=yes|no remote=yes|no. describe=true answers HEAD's own position instead - nearest tag, commits on top of it, short sha, dirty flag - which is the MinVer question a release asks. root= answers about any absolute directory, tagged outside-workspace.")]
    public Task<string> History(
            [Description("Commit, branch or range to list, e.g. main, HEAD~20 or v0.32.0..HEAD. Empty lists from HEAD backwards.")] string? baseRef = null,
            [Description("Limit to one path or pathspec, e.g. src or src/**/*.cs.")] string? path = null,
            [Description("Only commits whose diff added or removed this literal - git's pickaxe.")] string? contains = null,
            [Description("Only commits whose subject or body matches this text.")] string? message = null,
            [Description("One commit instead of a listing: its subject and one line per file with added and deleted counts. Cannot be combined with baseRef=, contains= or message=.")] string? commit = null,
            [Description("List tags instead of commits, newest version first - name, short sha, date. Refused beside baseRef=, path=, contains=, message= or commit=.")] bool tags = false,
            [Description("Answer HEAD's position instead of a listing: nearest tag, commits since it, short sha, dirty flag - one line. Refused beside every filter.")] bool describe = false,
            [Description("Beside tags=true, also read origin's tags and tag every row local=yes|no remote=yes|no. Rows only the remote has come FIRST, so the cap never drops them; they carry no date. Refused on its own.")] bool remote = false,
            [Description("Max commits, or tags (50).")] int maxResults = 0,
            [Description("Workspace or worktree name.")] string? workspace = null,
            [Description("Absolute directory to answer about instead of the loaded workspace. The answer is tagged outside-workspace.")] string? root = null,
            CancellationToken cancellationToken = default)
    {
        if (Conflicting(commit, baseRef, contains, message) is { } refusal)
            return Task.FromResult(refusal.Render());

        if (Published(remote, tags) is { } unmergeable)
            return Task.FromResult(unmergeable.Render());

        if (Unrelated(tags, commit, baseRef, contains, message, path) is { } tagged)
            return Task.FromResult(tagged.Render());

        if (Solo(describe, tags, commit, baseRef, contains, message, path) is { } positioned)
            return Task.FromResult(positioned.Render());

        return root is { Length: > 0 }
            ? OutsideAsync(root, full => HistoryAsync(full, baseRef, path, contains, message, commit, tags, describe, remote, NavigationTools.Cap(maxResults, 50), full, maxResults > 0, cancellationToken))
            : context.WithRootAsync(
                workspace,
                early => HistoryAsync(early, baseRef, path, contains, message, commit, tags, describe, remote, NavigationTools.Cap(maxResults, 50), null, maxResults > 0, cancellationToken),
                () => context.WithWorkingWorkspaceAsync(
                    workspace,
                    path,
                    loaded => HistoryAsync(loaded.Root, baseRef, path, contains, message, commit, tags, describe, remote, NavigationTools.Cap(maxResults, 50), null, maxResults > 0, cancellationToken)));
    }

    private static async Task<string> HistoryAsync(
            string root,
            string? baseRef,
            string? path,
            string? contains,
            string? message,
            string? commit,
            bool tags,
            bool describe,
            bool remote,
            int maxResults,
            string? outside,
            bool chosen,
            CancellationToken cancellationToken)
    {
        if (remote)
            return await RemoteTagsAsync(root, maxResults, outside, chosen, cancellationToken).ConfigureAwait(false);

        var arguments = Requested(baseRef, path, contains, message, commit, tags, describe, maxResults);
        var run = await GitRunner.ReadAsync(root, arguments, cancellationToken).ConfigureAwait(false);

        if (!run.IsOk)
            return (await UnresolvedAsync(root, commit ?? baseRef, run.Error!, cancellationToken).ConfigureAwait(false)).Render();

        return describe
            ? Describing(run.Value!, outside)
            : Rendered(run.Value!, Unit(tags, commit), commit ?? path ?? string.Empty, maxResults, outside, chosen);
    }

    private static async Task<TerseError> UnresolvedAsync(string root, string? reference, TerseError failure, CancellationToken cancellationToken)
    {
        if (reference is not { Length: > 0 })
            return failure;

        foreach (var name in RangeEnds(reference))
        {
            if (!await ResolvesAsync(root, name, cancellationToken).ConfigureAwait(false))
                return await MissingRefAsync(root, name, failure, cancellationToken).ConfigureAwait(false);
        }

        return failure;
    }

    private static async Task<TerseError> MissingRefAsync(string root, string name, TerseError failure, CancellationToken cancellationToken)
    {
        var tracking = "origin/" + name;

        return await ResolvesAsync(root, tracking, cancellationToken).ConfigureAwait(false)
            ? Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"{failure.Message} - '{name}' is not a local branch, tag or commit; only the remote-tracking '{tracking}' exists"),
                string.Create(CultureInfo.InvariantCulture, $"pass {tracking} in place of {name}"))
            : Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"{failure.Message} - '{name}' names no branch, tag or commit in this repository"),
                "check the spelling, list tags with history tags=true, or fetch the branch first");
    }

    private static async Task<bool> ResolvesAsync(string root, string name, CancellationToken cancellationToken) =>
        (await GitRunner.ReadAsync(root, ["rev-parse", "--verify", "--quiet", "--end-of-options", name + "^{commit}"], cancellationToken).ConfigureAwait(false)).IsOk;

    internal static List<string> RangeEnds(string reference)
    {
        var separator = reference.Contains("...", StringComparison.Ordinal) ? "..." : "..";
        var ends = new List<string>(2);

        foreach (var range in reference.AsSpan().Split(separator))
        {
            var end = reference.AsSpan(range).Trim();

            if (!end.IsEmpty)
                ends.Add(new string(end));
        }

        return ends;
    }

    private static string[] HistoryArguments(
            string? baseRef,
            string? path,
            string? contains,
            string? message,
            string? commit,
            int maxResults)
    {
        if (commit is { Length: > 0 } one)
            return ["--no-optional-locks", "show", "--stat=200", "--oneline", "--no-color", "--relative", "--no-renames", "--no-ext-diff", EndOfOptions, one, "--", path is { Length: > 0 } pathspec ? pathspec : "."];

        var command = new List<string>(10)
            {
                "log",
                "--no-color",
                "--relative",
                "--date=short",
                "--pretty=format:%h %ad %an %s",
                "--max-count=" + (maxResults + 1).ToString(CultureInfo.InvariantCulture),
            };

        if (contains is { Length: > 0 } literal)
            command.Add("-S" + literal);

        if (message is { Length: > 0 } subject)
            command.Add("--grep=" + subject);

        return Arguments(command, baseRef, path);
    }

    private static TerseError? Conflicting(string? commit, string? baseRef, string? contains, string? message)
    {
        if (commit is not { Length: > 0 })
            return null;

        var ignored = new List<string>(3);

        if (baseRef is { Length: > 0 })
            ignored.Add("baseRef=");

        if (contains is { Length: > 0 })
            ignored.Add("contains=");

        if (message is { Length: > 0 })
            ignored.Add("message=");

        return ignored.Count is 0
            ? null
            : Errors.Invalid(
                "commit= answers one commit, so it cannot be combined with " + string.Join(", ", ignored),
                "drop commit= to list commits with those filters, or drop the filters to describe that one commit");
    }

    private const int UntrackedFold = 5;

    private readonly record struct Listed(List<string> Rows, int Files, int Tracked);

    private static List<string> Kept(string untracked, FileGlob? exclude)
    {
        var kept = new List<string>();

        foreach (var line in untracked.AsSpan().EnumerateLines())
        {
            var path = line.Trim();

            if (!path.IsWhiteSpace() && !Dropped(exclude, path))
                kept.Add(new string(path));
        }

        return kept;
    }

    private static void Untracked(List<string> kept, List<string> rows, IReadOnlyList<string> paths)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var byDirectory = counts.GetAlternateLookup<ReadOnlySpan<char>>();

        Fold(kept, Tally(kept, Scopes(paths), byDirectory), byDirectory, rows);
    }

    private static ReadOnlySpan<char> TopDirectory(ReadOnlySpan<char> path, ReadOnlySpan<char> scope)
    {
        var start = Below(path, scope);
        var separator = path[start..].IndexOfAny('/', '\\');

        return separator > 0 ? path[..(start + separator)] : default;
    }

    private static bool Folded(string row)
    {
        var end = row.IndexOf("  ", StringComparison.Ordinal);

        return (end < 0 ? row.AsSpan() : row.AsSpan(0, end)).EndsWith("/**", StringComparison.Ordinal);
    }

    private static int Covered(IReadOnlyList<string> rows)
    {
        var files = 0;

        foreach (var row in rows)
            files += Files(row);

        return files;
    }

    private static int Files(string row)
    {
        const string Untracked = " untracked";

        if (!Folded(row) || !row.EndsWith(Untracked, StringComparison.Ordinal))
            return 1;

        var counted = row.AsSpan(0, row.Length - Untracked.Length);
        var marker = counted.LastIndexOf("  x", StringComparison.Ordinal);

        return marker >= 0 && int.TryParse(counted[(marker + 3)..], CultureInfo.InvariantCulture, out var folded)
            ? folded
            : 1;
    }

    private static string[] TagArguments(int maxResults) =>
    [
        "for-each-ref",
        "--sort=-v:refname",
        "--count=" + (maxResults + 1).ToString(CultureInfo.InvariantCulture),
        TagFormat,
        "refs/tags",
    ];

    private static string Unit(bool tags, string? commit) => tags
        ? "tags"
        : commit is { Length: > 0 } ? "lines" : "commits";

    private static List<string> Trimmed(string output)
    {
        var lines = new List<string>();

        foreach (var line in output.AsSpan().EnumerateLines())
        {
            if (!line.IsWhiteSpace())
                lines.Add(new string(line.Trim()));
        }

        return lines;
    }

    private static string Rendered(string output, string unit, string target, int maxResults, string? outside, bool chosen = false)
    {
        var lines = Trimmed(output);
        var response = new ResponseBuilder("history", target).Chosen(chosen);
        var shown = Math.Min(lines.Count, maxResults);

        response.Summary(shown, shown, unit);

        if (outside is { Length: > 0 })
            response.Note("outside-workspace  " + outside);

        if (lines.Count > maxResults)
            response.Note(More(unit, chosen));

        foreach (var line in lines.Capped(maxResults))
            response.Line(line);

        return response.ToString();
    }

    private static string More(string unit, bool chosen) => (unit, chosen) switch
    {
        ("tags", true) => "more tags exist than were listed",
        ("tags", false) => "more tags exist than were listed - raise maxResults=",
        (_, true) => "more commits match than were listed - narrow with path=, contains=, message= or baseRef=",
        _ => "more commits match than were listed - raise maxResults=, or narrow with path=, contains=, message= or baseRef=",
    };

    private static TerseError? Unrelated(bool tags, string? commit, string? baseRef, string? contains, string? message, string? path)
    {
        if (!tags)
            return null;

        var ignored = new List<string>(5);

        Ignored(ignored, "commit=", commit);
        Ignored(ignored, "baseRef=", baseRef);
        Ignored(ignored, "contains=", contains);
        Ignored(ignored, "message=", message);
        Ignored(ignored, "path=", path);

        return ignored.Count is 0
            ? null
            : Errors.Invalid(
                "tags=true lists the repository's tags, so it cannot be combined with " + string.Join(", ", ignored),
                "drop tags=true to list commits with those filters, or drop the filters to list the tags");
    }

    private static void Ignored(List<string> ignored, string name, string? value)
    {
        if (value is { Length: > 0 })
            ignored.Add(name);
    }

    private readonly record struct ChangeScope(bool Staged, bool Untracked, bool IgnoreWhitespace = false)
    {
        public string[] Command => (Staged, IgnoreWhitespace) switch
        {
            (true, true) => ["diff", "--cached", "-w"],
            (true, false) => ["diff", "--cached"],
            (false, true) => ["diff", "-w"],
            (false, false) => ["diff"],
        };
    }

    private static string Steer(string? baseRef, IReadOnlyList<string> paths)
    {
        var arguments = new StringBuilder("next: diff_symbols");

        if (baseRef is { Length: > 0 } reference)
            arguments.Append(" baseRef=\"").Append(reference).Append('"');

        for (var index = 0; index < paths.Count; index++)
            arguments.Append(index is 0 ? " path=\"" : ", then path=\"").Append(paths[index]).Append('"');

        return arguments.Append(UnscopedSteerTail).ToString();
    }

    private const string UnscopedSteerTail = " - maps each hunk onto the declaration that contains it";
    private const string UnscopedSteer = "next: diff_symbols" + UnscopedSteerTail;

    private static ResponseBuilder Steered(ResponseBuilder response, string steer) =>
        string.Equals(steer, UnscopedSteer, StringComparison.Ordinal) ? response.Offer("diff_symbols", steer) : response.Note(steer);

    private static string[] Requested(
        string? baseRef,
        string? path,
        string? contains,
        string? message,
        string? commit,
        bool tags,
        bool describe,
        int maxResults)
    {
        if (describe)
            return ["describe", "--tags", "--long", "--dirty", "--always"];

        return tags ? TagArguments(maxResults) : HistoryArguments(baseRef, path, contains, message, commit, maxResults);
    }

    private static string Describing(string output, string? outside)
    {
        var response = new ResponseBuilder("history", "describe");

        if (outside is { Length: > 0 })
            response.Note("outside-workspace  " + outside);

        response.Line(Position(output));

        return response.ToString();
    }

    private static string Position(string output)
    {
        var text = output.AsSpan().Trim();
        var dirty = text.EndsWith("-dirty", StringComparison.Ordinal);
        var described = dirty ? text[..^"-dirty".Length] : text;
        var marker = described.LastIndexOf("-g", StringComparison.Ordinal);
        var state = dirty ? "true" : "false";

        if (marker < 0)
            return string.Create(CultureInfo.InvariantCulture, $"tag=NONE  sha={described}  dirty={state}  no tag is reachable from HEAD");

        var head = described[..marker];
        var ahead = head.LastIndexOf('-');

        return ahead < 0
            ? string.Create(CultureInfo.InvariantCulture, $"tag=NONE  sha={described[(marker + 2)..]}  dirty={state}  no tag is reachable from HEAD")
            : string.Create(CultureInfo.InvariantCulture, $"tag={head[..ahead]}  ahead={head[(ahead + 1)..]}  sha={described[(marker + 2)..]}  dirty={state}");
    }

    private static TerseError? Solo(bool describe, bool tags, string? commit, string? baseRef, string? contains, string? message, string? path)
    {
        if (!describe)
            return null;

        var ignored = new List<string>(6);

        Ignored(ignored, "tags=true", tags ? "true" : null);
        Ignored(ignored, "commit=", commit);
        Ignored(ignored, "baseRef=", baseRef);
        Ignored(ignored, "contains=", contains);
        Ignored(ignored, "message=", message);
        Ignored(ignored, "path=", path);

        return ignored.Count is 0
            ? null
            : Errors.Invalid(
                "describe=true answers HEAD's position against the nearest tag, so it cannot be combined with " + string.Join(", ", ignored),
                "drop describe=true to list commits or tags with those filters, or drop the filters to answer the position");
    }

    private async Task<string> ListMemoizedAsync(
        LoadedWorkspace loaded,
        IReadOnlyList<string> paths,
        string? exclude,
        int maxResults,
        ChangeScope scope,
        bool capped,
        CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var stamp = await GitStampAsync(loaded, cancellationToken).ConfigureAwait(false);
        var stamped = Stopwatch.GetElapsedTime(started);
        var key = string.Join('\u0001', loaded.Root, string.Join('\u0002', paths), exclude, maxResults.ToString(CultureInfo.InvariantCulture), scope.ToString(), capped.ToString());

        if (stamp.Value is not null && listings.Replay(key, stamp.Value, started) is { } replay)
            return replay;

        var listing = await ListTimedAsync(loaded.Root, null, paths, exclude, maxResults, null, scope, capped, cancellationToken).ConfigureAwait(false);
        var note = listing.Text.StartsWith("ERROR", StringComparison.Ordinal) ? null : listings.Remember(key, stamp.Value, stamp.Unavailable, listing.Text, started);
        var text = StampMove.Appended(listing.Text, note);

        return listing.Timing == default ? text : (listing.Timing with { Stamp = stamped }).Appended(text, listings.SlowAfter);
    }

    internal static async Task<GitStamp> GitStampAsync(LoadedWorkspace loaded, CancellationToken cancellationToken)
    {
        var sync = loaded.Sync;

        try
        {
            await sync.SyncAsync(loaded, null, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return new GitStamp(null, string.Concat("sync failed ", exception.GetType().Name));
        }

        if (sync.State is not WatchState.Active || sync.Gaps > 0 || sync.PendingCount > 0)
            return new GitStamp(null, string.Create(CultureInfo.InvariantCulture, $"watch={sync.State} gaps={sync.Gaps} pending={sync.PendingCount}"));

        if (await GitLayoutAsync(loaded.Root, cancellationToken).ConfigureAwait(false) is not { } git)
            return new GitStamp(null, "no git layout");

        var stamp = new StringBuilder(192);

        stamp.Append(CultureInfo.InvariantCulture, $"generations={sync.Generations} events={sync.Events} stirred={sync.Stirred}");
        StatInto(stamp, "index", Path.Combine(git.Own, "index"));
        StatInto(stamp, "HEAD", Path.Combine(git.Own, "HEAD"));
        StatInto(stamp, "packed-refs", Path.Combine(git.Common, "packed-refs"));

        if (await HeadTargetAsync(git.Own, cancellationToken).ConfigureAwait(false) is { } head)
            StatInto(stamp, "ref", Path.Combine(git.Common, head));

        return new GitStamp(stamp.ToString(), null, git.Own);
    }

    private static async Task<string?> HeadTargetAsync(string git, CancellationToken cancellationToken)
    {
        try
        {
            var head = await File.ReadAllTextAsync(Path.Combine(git, "HEAD"), cancellationToken).ConfigureAwait(false);

            return head.StartsWith("ref: ", StringComparison.Ordinal) ? head[5..].Trim() : null;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void StatInto(StringBuilder stamp, string name, string path)
    {
        var file = new FileInfo(path);

        if (file.Exists)
            stamp.Append(CultureInfo.InvariantCulture, $" {name}={file.LastWriteTimeUtc.Ticks}:{file.Length}");
        else
            stamp.Append(' ').Append(name).Append("=absent");
    }

    private const string TagPrefix = "refs/tags/";
    private const int ShortSha = 7;

    private const string Peeled = "^{}";
    private static readonly string[] RemoteTagArguments = ["ls-remote", "--tags", "origin"];

    private static void Recorded(Dictionary<string, string> tags, string line)
    {
        var text = line.AsSpan();
        var tab = text.IndexOf('\t');

        if (tab <= 0)
            return;

        var reference = text[(tab + 1)..].Trim();

        if (!reference.StartsWith(TagPrefix, StringComparison.Ordinal))
            return;

        var name = reference[TagPrefix.Length..];

        tags[new string(name.EndsWith(Peeled, StringComparison.Ordinal) ? name[..^Peeled.Length] : name)] = new string(text[..Math.Min(tab, ShortSha)]);
    }

    private static Dictionary<string, string> RemoteTags(string output)
    {
        var tags = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var line in Trimmed(output))
            Recorded(tags, line);

        return tags;
    }

    private static string TagName(string line)
    {
        var text = line.AsSpan();
        var space = text.IndexOf(' ');

        return new string(space < 0 ? text : text[..space]);
    }

    internal static string MergedTags(string local, string remote)
    {
        var published = RemoteTags(remote);
        var locals = Trimmed(local);
        var listed = new HashSet<string>(locals.Count, StringComparer.Ordinal);

        foreach (var line in locals)
            listed.Add(TagName(line));

        var lines = RemoteOnly(published, listed);

        foreach (var line in locals)
            lines.Add(line + (published.ContainsKey(TagName(line)) ? "  local=yes remote=yes" : "  local=yes remote=no"));

        return string.Join("\n", lines);
    }

    private static async Task<string> RemoteTagsAsync(string root, int maxResults, string? outside, bool chosen, CancellationToken cancellationToken)
    {
        var local = await GitRunner.ReadAsync(root, EveryTagArguments, cancellationToken).ConfigureAwait(false);

        if (!local.IsOk)
            return local.Error!.Render();

        var published = await GitRunner.ReadAsync(root, RemoteTagArguments, cancellationToken).ConfigureAwait(false);

        return published.IsOk
            ? Rendered(MergedTags(local.Value!, published.Value!), "tags", string.Empty, maxResults, outside, chosen)
            : published.Error!.Render();
    }

    private static TerseError? Published(bool remote, bool tags) => remote && !tags
        ? Errors.Invalid(
            "remote=true merges the remote's tag list into the local one, so it only answers beside tags=true",
            "pass tags=true remote=true to compare the two tag lists, or drop remote= to list commits")
        : null;

    private static int Below(ReadOnlySpan<char> path, ReadOnlySpan<char> scope)
    {
        if (scope.IsEmpty || path.Length <= scope.Length || !path.StartsWith(scope, StringComparison.OrdinalIgnoreCase))
            return 0;

        return path[scope.Length] is '/' or '\\' ? scope.Length + 1 : 0;
    }

    private static ReadOnlySpan<char> Scope(string? path)
    {
        if (path is not { Length: > 0 })
            return default;

        var span = Bare(path.AsSpan()).TrimEnd(Separators);
        var wildcard = span.IndexOfAny('*', '?');

        if (wildcard < 0)
            return span;

        var cut = span[..wildcard].LastIndexOfAny(Separators);

        return cut > 0 ? span[..cut] : default;
    }

    private static ReadOnlySpan<char> Separators => "/\\";

    private static ReadOnlySpan<char> Bare(ReadOnlySpan<char> path)
    {
        var span = path;

        if (span.StartsWith(":(", StringComparison.Ordinal) && span.IndexOf(')') is var close and >= 0)
            span = span[(close + 1)..];

        while (span.Length > 1 && span[0] is '.' && span[1] is '/' or '\\')
            span = span[2..];

        return span;
    }

    private static int[] Tally(
            List<string> kept,
            string[] scopes,
            Dictionary<string, int>.AlternateLookup<ReadOnlySpan<char>> byDirectory)
    {
        var lengths = new int[kept.Count];

        for (var index = 0; index < lengths.Length; index++)
        {
            var directory = TopDirectory(kept[index], Nearest(kept[index], scopes));

            lengths[index] = directory.Length;

            if (!directory.IsEmpty && !byDirectory.TryAdd(directory, 1))
                byDirectory[directory] += 1;
        }

        return lengths;
    }

    private static void Fold(
            List<string> kept,
            int[] lengths,
            Dictionary<string, int>.AlternateLookup<ReadOnlySpan<char>> byDirectory,
            List<string> rows)
    {
        var folded = new HashSet<string>(StringComparer.Ordinal);
        var seen = folded.GetAlternateLookup<ReadOnlySpan<char>>();

        for (var index = 0; index < kept.Count; index++)
        {
            var directory = kept[index].AsSpan(0, lengths[index]);

            if (directory.IsEmpty || byDirectory[directory] <= UntrackedFold)
                rows.Add(kept[index] + UncountedUntracked);
            else if (seen.Add(directory))
                rows.Add(string.Create(CultureInfo.InvariantCulture, $"{directory}/**  +? -?  ?  x{byDirectory[directory]} untracked"));
        }
    }
    private static async Task CountUntrackedAsync(string root, List<string> rows, int first, CancellationToken cancellationToken)
    {
        var budget = UntrackedCountBudget;

        for (var index = first; index < rows.Count && budget > 0; index++)
        {
            if (!rows[index].EndsWith(UncountedUntracked, StringComparison.Ordinal) || Folded(rows[index]))
                continue;

            var path = rows[index][..^UncountedUntracked.Length];

            budget--;

            if (await UntrackedFile.LinesAsync(Path.Join(root, path), cancellationToken).ConfigureAwait(false) is { } lines)
                rows[index] = string.Create(CultureInfo.InvariantCulture, $"{path}  +{lines} -0  ?");
        }
    }

    private static ReadOnlySpan<char> Normalized(ReadOnlySpan<char> scope, Span<char> buffer)
    {
        for (var index = 0; index < scope.Length; index++)
            buffer[index] = scope[index] is '\\' ? '/' : scope[index];

        return buffer[..scope.Length];
    }

    private static string? Unmatched(string root, string? path)
    {
        var concrete = Bare(path.AsSpan()).TrimEnd(Separators);

        if (!Concrete(concrete) || Path.Exists(Rooted(root, concrete)))
            return null;

        return concrete.ContainsAny(' ', '\t')
            ? string.Create(CultureInfo.InvariantCulture, $"WARNING path='{path}' names nothing on disk, so this 0 proves nothing - path= is ONE pathspec and a space does not split it; call once per path, or pass their common parent")
            : string.Create(CultureInfo.InvariantCulture, $"WARNING path='{path}' names nothing on disk, so this 0 proves nothing - check the spelling, or find_files name= to locate it");
    }

    private static string Rooted(string root, ReadOnlySpan<char> path) =>
            Path.IsPathRooted(path) ? new string(path) : Path.Join(root, path);

    private static bool Concrete(ReadOnlySpan<char> path) =>
            !path.IsEmpty && path[0] is not ':' && path.IndexOfAny('*', '?') < 0;

    private readonly record struct DiffShape(bool Staged, bool IgnoreWhitespace, int Unified)
    {
        private const int MaxUnified = 1000;

        public static Result<DiffShape> From(bool staged, bool ignoreWhitespace, int unified) => unified is < -1 or > MaxUnified
            ? Result.Fail<DiffShape>(Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"unified={unified} is outside -1..{MaxUnified}"),
                "pass unified=0 for -U0 hunks, a small positive count for more context, or omit it for git's default 3"))
            : Result.Ok(new DiffShape(staged, ignoreWhitespace, unified));

        public string[] Command
        {
            get
            {
                var command = new List<string>(5) { "diff" };

                if (Staged)
                    command.Add("--cached");

                command.Add("--no-color");

                if (IgnoreWhitespace)
                    command.Add("-w");

                if (Unified >= 0)
                    command.Add(string.Create(CultureInfo.InvariantCulture, $"-U{Unified}"));

                return [.. command];
            }
        }
    }

    private const string TagFormat = "--format=%(refname:short) %(if)%(*objectname)%(then)%(*objectname:short)%(else)%(objectname:short)%(end) %(if)%(*committerdate)%(then)%(*committerdate:short)%(else)%(creatordate:short)%(end)";
    private static readonly string[] EveryTagArguments = ["for-each-ref", "--sort=-v:refname", TagFormat, "refs/tags"];

    private static List<string> RemoteOnly(Dictionary<string, string> published, HashSet<string> listed)
    {
        var names = new List<string>(published.Count);

        foreach (var name in published.Keys)
        {
            if (!listed.Contains(name))
                names.Add(name);
        }

        names.Sort(Newest);

        var lines = new List<string>(names.Count + listed.Count);

        foreach (var name in names)
            lines.Add(name + " " + published[name] + "  local=no remote=yes");

        return lines;
    }

    private static int Newest(string left, string right)
    {
        var leftParsed = ReleaseVersion.TryParse(left, out var leftVersion);
        var rightParsed = ReleaseVersion.TryParse(right, out var rightVersion);

        return (leftParsed, rightParsed) switch
        {
            (true, true) when leftVersion.IsNewerThan(rightVersion) => -1,
            (true, true) when rightVersion.IsNewerThan(leftVersion) => 1,
            (true, false) => -1,
            (false, true) => 1,
            _ => string.CompareOrdinal(right, left),
        };
    }

    private const string UncountedUntracked = "  +? -?  ?";
    private const int UntrackedCountBudget = 100;

    private static async Task<string> UntrackedDiffAsync(string root, string? baseRef, IReadOnlyList<string> paths, DiffShape shape, CancellationToken cancellationToken)
    {
        if (shape.Staged || baseRef is { Length: > 0 } || paths.Count is 0)
            return string.Empty;

        var listed = await GitRunner.ReadAsync(root, ["--no-optional-locks", "-c", "core.quotePath=false", "ls-files", "--others", "--exclude-standard", "--", .. paths], cancellationToken).ConfigureAwait(false);

        return await BudgetedAsync(root, Kept(listed.IsOk ? listed.Value! : string.Empty, null), cancellationToken).ConfigureAwait(false);
    }

    private const int UntrackedDiffFiles = 100;
    private const int UntrackedDiffChars = 4 * 1024 * 1024;

    private static async Task<string> BudgetedAsync(string root, IEnumerable<string> files, CancellationToken cancellationToken)
    {
        var diffs = new StringBuilder();
        var shown = 0;
        var skipped = 0;

        foreach (var file in files)
        {
            if (shown >= UntrackedDiffFiles || diffs.Length >= UntrackedDiffChars)
            {
                skipped++;
                continue;
            }

            diffs.Append(await UntrackedFile.DiffAsync(root, file, cancellationToken).ConfigureAwait(false));
            shown++;
        }

        return skipped is 0
            ? diffs.ToString()
            : diffs.Append(CultureInfo.InvariantCulture, $"{skipped} more untracked file(s) not shown - narrow path= to read them\n").ToString();
    }

    internal readonly record struct GitLayout(string Own, string Common);

    internal static async Task<GitLayout?> GitLayoutAsync(string root, CancellationToken cancellationToken)
    {
        for (var current = root; current is { Length: > 0 };)
        {
            var candidate = Path.Combine(current, ".git");

            if (Directory.Exists(candidate))
                return new GitLayout(candidate, candidate);

            if (File.Exists(candidate))
                return await LinkedAsync(current, candidate, cancellationToken).ConfigureAwait(false);

            current = Path.GetDirectoryName(current) ?? string.Empty;
        }

        return null;
    }

    private static async Task<GitLayout?> LinkedAsync(string directory, string file, CancellationToken cancellationToken)
    {
        if (Pointed(directory, await ContentAsync(file, cancellationToken).ConfigureAwait(false), "gitdir:") is not { } own || !Directory.Exists(own))
            return null;

        var common = Pointed(own, await ContentAsync(Path.Combine(own, "commondir"), cancellationToken).ConfigureAwait(false), string.Empty) ?? own;

        return Directory.Exists(common) ? new GitLayout(own, common) : null;
    }

    private static async Task<string?> ContentAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            return await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? Pointed(string relativeTo, string? content, string prefix)
    {
        var line = content.AsSpan().Trim();

        if (!line.StartsWith(prefix, StringComparison.Ordinal))
            return null;

        var target = line[prefix.Length..].Trim();

        return target.IsEmpty ? null : Path.GetFullPath(Path.IsPathRooted(target) ? new string(target) : Path.Join(relativeTo, target));
    }

    private static readonly string[] OthersCommand = ["--no-optional-locks", "-c", "core.quotePath=false", "ls-files", "--others", "--exclude-standard", "--"];
    private static readonly string[] WholeTree = ["."];

    private static string[] Scopes(IReadOnlyList<string> paths)
    {
        var scopes = new string[paths.Count];
        Span<char> buffer = stackalloc char[256];

        for (var index = 0; index < scopes.Length; index++)
        {
            var raw = Scope(paths[index]);
            var target = raw.Length <= buffer.Length ? buffer : new char[raw.Length];

            scopes[index] = new string(Normalized(raw, target));
        }

        return scopes;
    }

    private static ReadOnlySpan<char> Nearest(ReadOnlySpan<char> file, string[] scopes)
    {
        var nearest = ReadOnlySpan<char>.Empty;

        foreach (var scope in scopes)
        {
            if (scope.Length > nearest.Length && Below(file, scope) > 0)
                nearest = scope;
        }

        return nearest;
    }

    private static string? FirstUnmatched(string root, IReadOnlyList<string> paths)
    {
        foreach (var path in paths)
        {
            if (Unmatched(root, path) is { } warning)
                return warning;
        }

        return null;
    }

    internal readonly record struct GitStamp(string? Value, string? Unavailable, string? Own = null);
}
