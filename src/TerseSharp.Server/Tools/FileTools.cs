using System.Collections.Immutable;
using ModelContextProtocol.Server;

namespace TerseSharp.Server.Tools;

[McpServerToolType]
public sealed partial class FileTools(ToolContext context)
{
    [McpServerTool(Name = "read_text", ReadOnly = true)]
    [Description("Read any file, line-ranged. paths= reads up to 10 files in ONE response. Replaces one call per file: one that does not resolve is reported inline as NOT_FOUND, and ranges=[\"42\", \"101-102\"] reads DISCONTINUOUS ranges of one file. select= prints one JSON node. A .cs path asked for whole - no line range, lines, ranges or tail - answers its OUTLINE plus a steer, a third of the tokens; verbose=true or any line range returns the text. A markdown file over 8000 characters answers its SECTION MAP the same way; headings=, section=, columns= and cellChars= address it without reading it whole. tail=N reads a long log; a clipped read names the line to continue from. ref= reads it at a git ref; <x.zip>!/<entry> reads one archive entry.")]
    public Task<string> ReadText(
                [Description("Path, absolute or workspace-relative.")] string? path = null,
                [Description("Several files answered in one response, at most 10; the rest are named in next:. Combines with path, which is taken first; a blank entry is refused by name.")] string?[]? paths = null,
                [Description("First line, 1-based. 0 = start of file.")] int startLine = 0,
                [Description("Last line, 1-based. 0 = end of file.")] int endLine = 0,
                [Description("Discontinuous ranges of one file, at most 20, each \"42\" or \"101-102\"; refused beside every other range or markdown view.")] string?[]? ranges = null,
                [Description("\"40-200\" or \"42\": startLine/endLine as one value.")] string? lines = null,
                [Description("Maximum lines returned, default 2000; the response is truncated, never refused. With headings=true it bounds the SECTIONS listed.")] int maxLines = 0,
                [Description("Maximum characters of file text, default 40960 at most 47104; one budget shared across a paths= batch.")] int maxChars = 0,
                [Description("Return the last N lines instead of a range, the way tail -n does. Overrides startLine and endLine.")] int tail = 0,
                [Description("End the answer with the file's byte length as bytes=N, once per paths= entry. Default false.")] bool bytes = false,
                [Description("End the answer with the whole file's token cost as tokens=N, whatever range was read. Default false.")] bool tokens = false,
                [Description("End the answer with the file's last-write time as stamp=<round-trip UTC>. Feed it back to edit_text as ifUnchangedSince=. Default false.")] bool stamp = false,
                [Description("Markdown only: return the heading map (line ranges, no body) instead of the text.")] bool headings = false,
                [Description("With headings=true, the deepest level to list: 2 keeps # and ##. Default 0, every level.")] int maxLevel = 0,
                [Description("Markdown only: return only this section, e.g. '## Commands'. The heading level is optional.")] string? section = null,
                [Description("With section=, the 1-based index when that heading repeats. Default 0 requires exactly one match.")] int occurrence = 0,
                [Description("JSON only: print this node alone, e.g. $.paths['/bonds'].get or $.servers[0]. Not with a line range.")] string? select = null,
                [Description("Markdown only: comma-separated table column headers to project every row down to, e.g. 'Finding,Tool'. Composes with section=; a column no table declares, and headings=/startLine=/endLine=/tail= beside it, are refused by name.")] string? columns = null,
                [Description("With columns=, the maximum characters per projected cell; a longer one is clipped and counted. Default 0, the whole cell; below 8 refused.")] int cellChars = 0,
                [Description("Return the file verbatim, blank lines kept. A whole .cs path answers its text, not its outline; a line range needs no verbose. Default false.")] bool verbose = false,
                [Description("Git ref to read every path at, e.g. main - replaces git show <ref>:<path>.")] string? @ref = null,
                [Description("Workspace or worktree name.")] string? workspace = null,
                CancellationToken cancellationToken = default)
    {
        var combined = PluralPaths.Spill(path, paths, "paths");

        if (!combined.IsOk)
            return Task.FromResult(combined.Error!.Render());

        if (Refused(section, occurrence, headings, maxLevel, columns, cellChars) is { } refusal)
            return Task.FromResult(refusal.Render());

        var lined = Lined(lines, startLine, endLine, tail, ranges);

        if (!lined.IsOk)
            return Task.FromResult(lined.Error!.Render());

        (startLine, endLine) = lined.Value;

        if (RefusedRanges(ranges, startLine, endLine, tail, headings, columns, section) is { } ranged)
            return Task.FromResult(ranged.Render());

        var spans = ranges is { Length: > 0 } requested
            ? FileService.ParseSpans(requested)
            : default;

        if (spans.Error is { } malformed)
            return Task.FromResult(malformed.Render());

        var request = new FileService.ReadRequest(
            new FileService.LineRange(startLine, endLine, Lines(maxLines), Characters(maxChars), spans.Value),
            headings,
            section,
            verbose,
            Math.Max(0, tail),
            bytes,
            Columns: Columned(columns),
            Occurrence: Math.Max(0, occurrence),
            MaxLevel: Math.Max(0, maxLevel),
            Tokens: tokens,
            CellChars: Math.Max(0, cellChars),
            Stamp: stamp,
            Select: select?.Trim());

        var whole = WholeRead(startLine, endLine, tail, maxLines, maxChars, section, headings, verbose)
            && (columns, select) is (null, null or "")
            && ranges is not { Length: > 0 };

        var spilled = combined.Value;
        var site = new ReadSite(workspace, @ref);
        var trailer = spilled.Trailer("read_text", "paths", PluralPaths.Argument("ref", @ref));

        return spilled.Taken is [var single]
            ? PluralPaths.TrailedAsync(ReadEntryAsync(single, request, whole, site, cancellationToken), trailer)
            : ReadManyAsync(spilled, request, whole, site, trailer, cancellationToken);
    }
    private static bool WholeRead(
int startLine,
int endLine,
int tail,
int maxLines,
int maxChars,
string? section,
bool headings,
bool verbose) =>
!verbose
&& !headings
&& section is null
&& (startLine, endLine, tail, maxLines, maxChars) is ( <= 0, <= 0, <= 0, <= 0, <= 0);
    private static int Characters(int requested) =>
        requested <= 0 ? FileService.DefaultResponseCharacters : Math.Min(requested, FileService.MaxResponseCharacters);

    private Task<string> Read(
        string path,
        FileService.ReadRequest request,
        string? workspace,
        CancellationToken cancellationToken) =>
        Unhoused(path)
            ? ToolBoundary.RunAsync(() => UnwrappedAsync(FileService.ReadOutsideAsync(path, request, cancellationToken)))
            : context.WithRootAsync(
                workspace,
                root => FileService.ReadUnderAsync(root, path, request, cancellationToken) is { } early
                    ? UnwrappedAsync(early)
                    : Housed(path, request, workspace, cancellationToken),
                () => Housed(path, request, workspace, cancellationToken));

    private Task<string> Housed(
        string path,
        FileService.ReadRequest request,
        string? workspace,
        CancellationToken cancellationToken) =>
        context.WithWorkspaceAsync(
            workspace,
            path,
            loaded => UnwrappedAsync(FileService.ReadTextAsync(loaded, path, request, cancellationToken)),
            semantic: false,
            cancellationToken);

    private bool Unhoused(string path) => context.Unhoused(path);

    private static async Task<string> UnwrappedAsync(Task<Result<string>> read) =>
        NavigationTools.Unwrap(await read.ConfigureAwait(false));

    [McpServerTool(Name = "write_text")]
    [Description("Create or overwrite a file atomically, delete one with delete=true, or restore one from a git ref (ref=HEAD). files=[{path,content,force}, ...] writes up to 25 files under ONE compile gate. A .cs file is compile-gated like replace_symbol - rolled back on a new error unless allowErrors=true - except a CS0246/CS0234 a NEW file cannot resolve, which lands as UNRESOLVED; a rollback, previewed or not, a force refusal or a landing dryRun ends with a retryWith token holding the content. A new .cs file no project globs needs force=true and stays ungated. force=true also writes outside every workspace root, never into another loaded one. delete=true removes a file or an EMPTY directory, recursive=true the tree. stage=true writes the git index instead.")]
    public Task<string> WriteText(
        [Description("Path, absolute or workspace-relative.")] string? path = null,
        [Description("Full new content. Omit only with delete=true, ref= or retryWith=; an empty write needs allowEmpty=true.")] string? content = null,
        [Description("Up to 25 files, each {path, content, force}; top-level force= covers every entry. Beside retryWith= each replaces the held file of its path or is added. Not with path, content, ref or delete=true.")] FileService.FileWrite[]? files = null,
        [Description("Delete the file instead of writing it. Refused on a path outside the workspace root, and on a .cs file without force=true.")] bool delete = false,
        [Description("With delete=true on a DIRECTORY, remove it and everything under it. Refused when the tree holds a file this workspace compiles unless force=true. Default false.")] bool recursive = false,
        [Description("Git ref to restore the file's content from, e.g. HEAD. Not with content, files or delete; the restored write is gated like any other.")] string? @ref = null,
        [Description("Permit empty content, which truncates the file. Default false.")] bool allowEmpty = false,
        [Description("Diff only, write nothing.")] bool dryRun = false,
        [Description("Allow creating a .cs file no project globs or deleting one, writing one no project compiles, and a write outside every workspace root. Compile-gated when a project compiles it.")] bool force = false,
        [Description("Write a .cs file even if it breaks the build; dryRun then checks policy only.")] bool allowErrors = false,
        [Description("Return the full diff, not one line.")] bool verbose = false,
        [Description("Workspace or worktree name.")] string? workspace = null,
        [Description("Apply a write the .terse.json code policy would reject; the response names every rule it bypassed. Default false.")] bool allowPolicy = false,
        [Description(StaleHelp)] string? ifUnchangedSince = null,
        [Description("Token a rejected write or a dryRun printed on its LAST line, e.g. r3. It holds every file's content, so the retry re-sends nothing. A path or content you pass outranks a one-file token's held one.")] string? retryWith = null,
        [Description("Namespaces added to each replayed .cs file, in a batch where used. Only with retryWith=.")] string[]? usings = null,
        [Description("Replace a file even when this write keeps under a quarter of its content lines; force=true does not lift that refusal.")] bool overwrite = false,
        [Description("Write content= to the git INDEX only, as git add would stage it, working tree untouched; with ref= reset that path's index entry to the ref. Default false.")] bool stage = false,
        CancellationToken cancellationToken = default)
    {
        if (@ref is { Length: > 0 } && (delete || content is not null || files is { Length: > 0 }))
        {
            return Task.FromResult(Errors.Invalid(
                "ref= restores one file's content, so it cannot be combined with content, files or delete",
                "pass ref with path alone to restore, or content alone to write new text").Render());
        }

        var options = new WriteOptions(dryRun, force, allowErrors, verbose, allowPolicy, ifUnchangedSince, overwrite);

        if (stage)
            return Staging(workspace, new StageArguments(path, content, @ref, files is { Length: > 0 } || delete || retryWith is { Length: > 0 }), options, cancellationToken);

        if (retryWith is { Length: > 0 } token)
        {
            return files is { Length: > 0 } corrections
                ? Corrected(Refused(path, content, delete, allowEmpty, corrections), workspace, new FileCorrection(token, corrections, usings, allowEmpty), options, cancellationToken)
                : Replayed(token, workspace, path, content, usings, options, cancellationToken);
        }

        var unforced = UnforcedWrite(force || dryRun || delete, path, files);

        return UnresolvedWorkspace.HeldAsync(
            Noted(
                files is { Length: > 0 } batch
                    ? WrittenMany(workspace, path, content, delete, allowEmpty, batch, options, null, null, cancellationToken)
                    : WrittenOne(workspace, path, content, delete, recursive, @ref, allowEmpty, usings, options, cancellationToken),
                unforced,
                "write_text",
                verbose),
            delete || ifUnchangedSince is { Length: > 0 } ? default : UnresolvedWorkspace.Writing(files, new FileService.FileWrite(path ?? string.Empty, content ?? string.Empty, force), overwrite, usings));
    }

    private Task<string> Written(
        string? workspace,
        string path,
        string? content,
        bool allowEmpty,
        WriteOptions options,
        string[]? usings,
        CancellationToken cancellationToken)
    {
        if (content is null || (content.Length is 0 && !allowEmpty))
        {
            return Task.FromResult(Errors.Invalid(
                content is null ? "content was not supplied" : "content is empty, which would truncate the file",
                "pass the full new content; to truncate deliberately pass allowEmpty=true, to remove the file pass delete=true").Render());
        }

        if (Foreign(workspace, path) is { } foreign)
            return Task.FromResult(foreign.Render());

        if (Unbound(path, options))
        {
            return context.RejectWrite() is { } rejection
                ? Task.FromResult(rejection)
                : ToolBoundary.RunAsync(() => UnwrappedAsync(FileService.WriteUnboundAsync(path, content, options.DryRun, options.Force, options.Verbose, options.AllowPolicy, cancellationToken)));
        }

        return Guarded(workspace, path, async loaded => Raced(loaded, [path], options.IfUnchangedSince) is { } raced
            ? await raced.ConfigureAwait(false)
            : Previewed(
                options.DryRun,
                await LandedWrites.GuardedAsync(
                    loaded.Root,
                    [new FileService.FileWrite(path, content)],
                    options.DryRun,
                    () => FileService.WriteTextAsync(
                        loaded, path, content, options.DryRun, options.Force, options.AllowErrors, options.Verbose, options.AllowPolicy, options.Overwrite, cancellationToken),
                    cancellationToken).ConfigureAwait(false),
                new EditTools.Carry("write_text", [path], [content], Usings: usings, Forced: [options.Force], Overwrite: options.Overwrite),
                loaded.Root), cancellationToken: cancellationToken);
    }

    private readonly record struct WriteOptions(bool DryRun, bool Force, bool AllowErrors, bool Verbose, bool AllowPolicy = false, string? IfUnchangedSince = null, bool Overwrite = false);

    [McpServerTool(Name = "edit_text")]
    [Description("Replace a unique snippet in a file, or a whole markdown section with section=\"## Commands\" - place=append or prepend writes INSIDE it instead. toPath= MOVES a section=, row= or rows= into another markdown file. edits=[{oldText,newText}, ...] applies up to 25 edits in one call. Replaces one call per edit: an entry may carry its own path, and one whose anchor fails is held while the rest land. A non-unique match is refused naming its sites; replaceAll= takes up to 500. A .cs file a project compiles is edited as text, compile-gated like replace_symbol, edits= across .cs files as ONE change, and a rollback ends with a retryWith token holding the edits; force=true is for one no project compiles.")]
    public Task<string> EditText(
    [Description("Path, absolute or workspace-relative. With edits=, the default target of every entry carrying no path of its own.")] string? path = null,
    [Description("Replacement text. With section=, the whole new section including its heading, unless place= writes inside it. With row=, the row as it should read in the target.")] string? newText = null,
        [Description("Exact unique text to replace; a line of only ... stands for the lines between.")] string? oldText = null,
        [Description("Markdown only: replace this whole section, e.g. '## Commands' or '## A > ### B' (place= creates B). No oldText needed.")] string? section = null,
        [Description("Diff only, write nothing.")] bool dryRun = false,
        [Description("Edit a .cs file no project compiles.")] bool force = false,
        [Description("Write a .cs edit even if it breaks the build; dryRun then checks policy only.")] bool allowErrors = false,
        [Description("Return the full diff, not one line.")] bool verbose = false,
        [Description("Workspace or worktree name.")] string? workspace = null,
        [Description("1-based index of the match to replace when it repeats - the oldText match, or beside section= that heading. Default 0 requires one.")] int occurrence = 0,
        [Description("Replace EVERY occurrence of oldText in one pass. Refused beside occurrence= or section=.")] bool replaceAll = false,
        [Description("With section=, lowercase: append writes after its last non-blank line, prepend under its heading. Empty replaces it.")] string? place = null,
        [Description("Markdown only, with section=, row= or rows=: an EXISTING file to MOVE them into.")] string? toPath = null,
        [Description("With toPath=: ONE table row to move, matched on its first cell, e.g. I286.")] string? row = null,
        [Description("Up to 25 edits, each {oldText, newText} plus optional section, occurrence, replaceAll, place, path, force; one with only path and newText creates that file; entries sharing a path apply in order.")] FileService.TextEdit[]? edits = null,
        [Description("With toPath=: up to 25 rows, each {row, newText?}.")] FileService.TextRow[]? rows = null,
        [Description("Return the N lines around each change in POST-edit state, numbered. 1-10; 0 adds nothing.")] int context = 0,
        [Description(StaleHelp)] string? ifUnchangedSince = null,
        [Description("Token an answer printed; replays its edits. edits= corrects them by path=, else in held order; {} keeps one.")] string? retryWith = null,
        [Description("Namespaces added to each edited .cs file, as for a CS0246 rollback.")] string[]? usings = null,
        [Description("Override a policy reject.")] bool allowPolicy = false,
        CancellationToken cancellationToken = default)
    {
        if (retryWith is { Length: > 0 } token)
        {
            return (Bounded(context) ?? Unreplayable(path, ifUnchangedSince)) is { } bounded
                ? Task.FromResult(bounded.Render())
                : Retried(
                    new HeldRetry(
                        token,
                        workspace,
                        new FileService.EditRequest(string.Empty, string.Empty, null, dryRun, force, verbose, Context: context, AllowErrors: allowErrors, Usings: usings, AllowPolicy: allowPolicy),
                        new FileService.TextEdit(oldText, newText, section, occurrence, Place: place, ReplaceAll: replaceAll),
                        edits ?? []),
                    cancellationToken);
        }

        var anchor = Anchor(path, edits);

        if (!anchor.IsOk)
            return Task.FromResult(anchor.Error!.Render());

        if (Bounded(context) is { } refusal)
            return Task.FromResult(refusal.Render());

        var target = anchor.Value!;

        var sent = new FileService.EditRequest(oldText ?? string.Empty, newText ?? string.Empty, section, dryRun, force, verbose, occurrence, place, toPath, row, context, replaceAll, allowErrors, usings, allowPolicy);

        return UnresolvedWorkspace.HeldAsync(Noted(Guarded(
            workspace,
            target,
            loaded => Raced(loaded, Targets(path ?? target, edits, toPath), ifUnchangedSince) ?? EditedAsync(
                loaded,
                path ?? target,
                sent,
                newText,
                edits,
                rows,
                cancellationToken),
            TouchesCSharp(target, edits),
            cancellationToken), UnforcedEdit(force || dryRun, target, edits), "edit_text", verbose), Unresolved(path ?? target, sent, edits, ifUnchangedSince));
    }

    private static EditTools.Carry Unresolved(string target, FileService.EditRequest sent, FileService.TextEdit[]? edits, string? stamp) =>
        string.Concat(sent.ToPath, stamp, edits is { Length: > 0 } ? sent.OldText + sent.NewText + sent.Section : null) is { Length: > 0 } ? default : EditCarry(target, sent, edits);

    private const int MaxEditContext = 10;

    private static TerseError? Bounded(int context) => context is >= 0 and <= MaxEditContext
        ? null
        : Errors.Invalid(
            string.Create(CultureInfo.InvariantCulture, $"context={context} is outside 0-{MaxEditContext}"),
            string.Create(CultureInfo.InvariantCulture, $"pass 1-{MaxEditContext} lines of context, or 0 for the one-line answer"));

    private static Result<string> Anchor(string? path, FileService.TextEdit[]? edits)
    {
        if (path is { Length: > 0 })
            return Result.Ok(path);

        if (edits is not { Length: > 0 } batch)
        {
            return Result.Fail<string>(Errors.Invalid(
                "'path' is required and cannot be empty",
                "pass the file to edit, or pass edits=[...] where every entry declares its own path"));
        }

        var missing = Array.FindIndex(batch, edit => edit.Path is not { Length: > 0 });

        return missing < 0
            ? Result.Ok(batch[0].Path!)
            : Result.Fail<string>(Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"edits[{missing}] carries no path and no top-level path was passed"),
                "pass path= as the default target for the entries that have none, or give every entry its own path"));
    }

    [McpServerTool(Name = "find_files", ReadOnly = true)]
    [Description("Replaces Bash git ls-files. Locate files by glob under the workspace root, by name= for a plain file-name substring, or with tracked=true only the files git tracks. Use instead of Glob; bin, obj, .git, .vs, .idea, artifacts, TestResults, node_modules, directory symlinks and .claude session state are excluded; .claude/commands, agents, skills and hooks ARE listed. A listing of zero for a CONCRETE path answers ABSENT, EXCLUDED naming the rule that skips it, or EXISTS. stamps=true adds write times and sizes, depth=N folds a tree to its shape, and root= lists any absolute directory, tagged outside-workspace, or the entries of a .zip or .nupkg file. Pass globs to answer up to 10 globs in ONE response. Replaces one call per glob.")]
    public Task<string> FindFiles(
            [Description("Glob such as *.csproj, *Tests.cs, or a path glob like **/Views/*.xaml. ** spans directories, * and ? stop at a separator, and {a,b} matches either alternative.")] string? glob = null,
            [Description("Workspace or worktree name.")] string? workspace = null,
            [Description("Max results (100).")] int maxResults = 0,
            [Description("Alias for glob.")] string? pattern = null,
            [Description("Append each listed file's UTC last-write time and byte length. Default false.")] bool stamps = false,
            [Description("Alias for glob.")] string? query = null,
            [Description("Alias for glob.")] string? path = null,
            [Description("List only the files git tracks. Needs a git repository. Default false.")] bool tracked = false,
            [Description("Keep only the files whose FILE NAME contains this text, case-insensitively - no glob to get right. Used alone it searches every file; with glob= it filters what the glob selected.")] string? name = null,
            [Description("Fold every file below the Nth path segment into one directory row with its file count, so the answer is the shape of the tree. A directory with a single match stays that file. 0, the default, lists every file.")] int depth = 0,
            [Description("Absolute directory to list instead of the workspace, tagged outside-workspace. Refused beside tracked=true. An absolute .zip or .nupkg FILE lists its entries instead.")] string? root = null,
            [Description("Several globs in ONE response, at most 10. Replaces one call per glob: each gets its own header line and count, so a glob that matched nothing is visible. Combines with glob, taken first, and with root=.")] string?[]? globs = null,
            [Description("Glob of paths to drop after glob= or globs= selected them, e.g. tests/** or **/*.generated.cs.")] string? exclude = null,
            CancellationToken cancellationToken = default)
    {
        var chosen = Aliases.Chosen(Aliases.ScopeRemedy, new ParameterSpelling("glob", glob), new ParameterSpelling("pattern", pattern), new ParameterSpelling("query", query), new ParameterSpelling("path", path));

        if (!chosen.IsOk)
            return Task.FromResult(chosen.Error!.Render());

        var matcher = chosen.Value;

        if (root is { Length: > 0 } archive && File.Exists(archive))
        {
            return exclude is { Length: > 0 }
                ? Task.FromResult(Errors.Invalid("'exclude' was passed with an archive root=", "pass one glob= to keep the entries you want, or drop exclude=").Render())
                : Archived(archive, matcher, globs, maxResults, stamps, name, tracked, depth, cancellationToken);
        }

        if ((matcher, name, globs, root, depth) is (null or "", null or "", null or [], null or "", 0))
        {
            return Task.FromResult(Errors.Invalid(
                "neither 'glob' nor 'name' was supplied",
                "pass a glob, spelled glob or pattern or query or path, or 'name' to match a file name substring instead - or depth=1 for the shape of the whole tree").Render());
        }

        if (depth < 0)
        {
            return Task.FromResult(Errors.Invalid(
                "'depth' was negative",
                "pass depth=0 to list every file, or a positive segment count such as depth=2 to fold below it").Render());
        }

        if (root is { Length: > 0 } directory)
        {
            return Task.FromResult(tracked
                ? Errors.Invalid(
                    "'tracked' was passed with 'root', and this tool loads no repository for that directory",
                    "drop tracked=true to list every file under root=, or drop root= to list the tracked files of the workspace").Render()
                : ListedOutside(directory, matcher, globs, maxResults, stamps, name, depth, exclude));
        }

        if (globs is not { Length: > 0 })
            return One(matcher ?? string.Empty);

        var combined = PluralPaths.Combine(matcher, globs, "globs");

        if (!combined.IsOk)
            return Task.FromResult(combined.Error!.Render());

        return combined.Value is [var single]
            ? One(single)
            : ManyAsync(combined.Value, workspace, maxResults, stamps, tracked, name, depth, exclude, cancellationToken);

        Task<string> One(string chosenGlob) => context.WithRootAsync(
            workspace,
            early => ListedUnderAsync(early, chosenGlob, NavigationTools.Cap(maxResults, 100), stamps, tracked, name, depth, maxResults > 0, exclude, cancellationToken),
            () => Waited(chosenGlob));

        Task<string> Waited(string chosenGlob) => context.WithGlobbedWorkspaceAsync(
            workspace,
            [chosenGlob],
            loaded => ListedAsync(loaded, chosenGlob, NavigationTools.Cap(maxResults, 100), stamps, tracked, name, depth, maxResults > 0, exclude, cancellationToken));
    }

    [McpServerTool(Name = "search_text", ReadOnly = true)]
    [Description("Literal text search across the workspace, or across any absolute directory with root=. queries= searches up to 10 literals in ONE pass over the same file set. Replaces one call per literal: every record is tagged q1..qN by the position of its literal, and a line matching several is ONE record carrying all their tags. The count line is how many matching LINES exist, and a zero result proves absence in the files it searched - bin, obj, .git, .vs, .idea, artifacts, TestResults, node_modules, directory symlinks and .claude session state are skipped; .claude/commands, agents, skills and hooks ARE searched. context=N adds surrounding lines so a hit needs no follow-up read. paths= ORs up to 10 globs into one file set. Results are HEURISTIC: for a type or member name use search_symbols or find_usages.")]
    public Task<string> SearchText(
        [Description("Literal text to find.")] string? query = null,
        [Description("Optional file glob, e.g. *.json or **/Views/*.xaml. ** spans directories, * and ? stop at a separator.")] string? glob = null,
        [Description("Workspace or worktree name.")] string? workspace = null,
        [Description("Max results (100).")] int maxResults = 0,
        [Description("Lines of surrounding context per hit, 0-5. Default 0, which returns the matching line only.")] int context = 0,
        [Description("Collapse identical matching lines to one record carrying x<count>. Use on logs and generated output.")] bool unique = false,
        [Description("Absolute directory to search instead of the workspace, e.g. a log folder. The answer is tagged outside-workspace.")] string? root = null,
        [Description("Alias for query.")] string? pattern = null,
        [Description("Alias for glob.")] string? path = null,
        [Description("Glob of paths to drop after glob= has selected them, e.g. .research/** or **/*.generated.cs.")] string? exclude = null,
        [Description("Refused here: a literal's matched span is the literal you passed. Use search_regex, or countOnly=true for one count per file.")] bool matchesOnly = false,
        [Description("One line per file - path and its match count, q1=N per query - and no matched text. Refused beside matchesOnly=, unique= and context=. Default false.")] bool countOnly = false,
        [Description("Several literals searched in one pass over the same file set, at most 10, every record tagged q1..qN by position. Combines with query, which is taken first.")] string?[]? queries = null,
        [Description("Name the C# declaration each hit sits in - Type.Member, from syntax - so the record is an id get_symbol_source takes. .cs only; refused beside countOnly=. Default false.")] bool containers = false,
        [Description("Match whole words only: kept only where neither side is a letter, digit or underscore. Applies to query= and every queries= entry. Default false.")] bool word = false,
        [Description("Several globs OR-ed into one file set, at most 10; combines with glob, taken first.")] string?[]? paths = null,
        [Description("src or test: only files under that half's projects. Not with root=.")] string? scope = null,
        CancellationToken cancellationToken = default) =>
        Search(new TextQuery(query, glob, workspace, maxResults, Regex: false, context, unique, root, exclude, matchesOnly, queries, countOnly, containers, word, Globs: paths, TextAlias: pattern, GlobAlias: path, Half: scope), cancellationToken);

    [McpServerTool(Name = "search_regex", ReadOnly = true)]
    [Description("Regular-expression search across the workspace, or across any absolute directory with root=. Pass queries to search up to 10 expressions in ONE pass over the same file set. Replaces one call per expression: every record is tagged q1..qN by the position of its expression, and a line matching several is ONE record carrying all their tags (q1,q3). An expression that spans a line break is reported once, at the line its text starts on. The count line is how many matching LINES exist, at most one per line, and a zero result proves absence in the files it searched - bin, obj, .git, .vs, .idea, artifacts, TestResults, node_modules, directory symlinks and .claude session state are skipped; .claude/commands, agents, skills and hooks ARE searched. ^ and $ anchor each line; word= belongs to search_text, because \\b answers it here. context=N adds surrounding lines so a hit needs no follow-up read. paths= ORs up to 10 globs into one file set. Results are tagged HEURISTIC.")]
    public Task<string> SearchRegex(
        [Description(".NET regular expression.")] string? query = null,
        [Description("Optional file glob, e.g. *.cs or **/Views/*.xaml. ** spans directories, * and ? stop at a separator.")] string? glob = null,
        [Description("Workspace or worktree name.")] string? workspace = null,
        [Description("Max results (100).")] int maxResults = 0,
        [Description("Lines of surrounding context per hit, 0-5. Default 0, which returns the matching line only.")] int context = 0,
        [Description("Collapse identical matching lines to one record carrying x<count>. Use on logs and generated output.")] bool unique = false,
        [Description("Absolute directory to search instead of the workspace, e.g. a log folder. The answer is tagged outside-workspace.")] string? root = null,
        [Description("Alias for query.")] string? pattern = null,
        [Description("Alias for glob.")] string? path = null,
        [Description("Glob of paths to drop after glob= has selected them, e.g. .research/** or **/*.generated.cs.")] string? exclude = null,
        [Description("Print the matched span instead of the whole line, the way grep -o does; compose with unique=true for the distinct values of a shape. Default false.")] bool matchesOnly = false,
        [Description("One line per file - path and its match count, q1=N per expression - and no matched text. Refused beside matchesOnly=, unique= and context=. Default false.")] bool countOnly = false,
        [Description("Several expressions searched in one pass over the same file set, at most 10, every record tagged q1..qN by position. Combines with query, which is taken first.")] string?[]? queries = null,
        [Description("Name the C# declaration each hit sits in - Type.Member, from syntax - so the record is an id get_symbol_source takes. .cs only; refused beside countOnly=. Default false.")] bool containers = false,
        [Description("Several globs OR-ed into one file set, at most 10; combines with glob, taken first.")] string?[]? paths = null,
        [Description("src or test: only files under that half's projects. Not with root=.")] string? scope = null,
        CancellationToken cancellationToken = default) =>
        Search(new TextQuery(query, glob, workspace, maxResults, Regex: true, context, unique, root, exclude, matchesOnly, queries, countOnly, containers, Globs: paths, TextAlias: pattern, GlobAlias: path, Half: scope), cancellationToken);

    private Task<string> Search(TextQuery asked, CancellationToken cancellationToken)
    {
        var spelled = Spelled(asked);

        return spelled.IsOk
            ? Searched(spelled.Value, cancellationToken)
            : Task.FromResult(spelled.Error!.Render());
    }

    private static Result<TextQuery> Spelled(TextQuery asked)
    {
        var text = Aliases.Chosen(Aliases.TextRemedy, new ParameterSpelling("query", asked.Text), new ParameterSpelling("pattern", asked.TextAlias));

        if (!text.IsOk)
            return Result.Fail<TextQuery>(text.Error!);

        var scope = Aliases.Chosen(Aliases.ScopeRemedy, new ParameterSpelling("glob", asked.Glob), new ParameterSpelling("path", asked.GlobAlias));

        return scope.IsOk
            ? Result.Ok(asked with { Text = text.Value, Glob = scope.Value })
            : Result.Fail<TextQuery>(scope.Error!);
    }

    private Task<string> Searched(TextQuery request, CancellationToken cancellationToken)
    {
        if ((Refusable(request) ?? SearchHalf.Refusal(request.Half, request.Root)) is { } refusal)
            return Task.FromResult(refusal.Render());

        var requested = Requested(request);

        if (!requested.IsOk)
            return Task.FromResult(requested.Error!.Render());

        var globs = Globbed(request);

        return globs.IsOk
            ? Scanned(request, Scoped(request, requested.Value, globs.Value), cancellationToken)
            : Task.FromResult(globs.Error!.Render());
    }

    private static Result<ImmutableArray<string>> Requested(TextQuery request)
    {
        var patterns = ImmutableArray.CreateBuilder<string>();

        if (request.Text is { Length: > 0 } text)
            patterns.Add(text);

        foreach (var entry in request.Texts ?? [])
        {
            if (entry is not { Length: > 0 })
                return Result.Fail<ImmutableArray<string>>(Errors.Invalid("'queries' carries a blank entry", "drop it, or pass the literal you meant to search for"));

            patterns.Add(entry);
        }

        return Verified(patterns.DrainToImmutable());
    }

    private static Result<ImmutableArray<string>> Verified(ImmutableArray<string> patterns) => patterns switch
    {
        [] => Result.Fail<ImmutableArray<string>>(Errors.Blank("query", "pattern", "queries")),
        { Length: > TextSearchRequest.MaxPatterns } => Result.Fail<ImmutableArray<string>>(Errors.Invalid(
            string.Create(CultureInfo.InvariantCulture, $"{patterns.Length} patterns were requested - query plus queries - more than the {TextSearchRequest.MaxPatterns} one pass answers"),
            string.Create(CultureInfo.InvariantCulture, $"send at most {TextSearchRequest.MaxPatterns} per call, or narrow the file set with glob="))),
        _ => Result.Ok(patterns),
    };

    private static TextSearchRequest Scoped(TextQuery request, ImmutableArray<string> patterns, ImmutableArray<string> globs) => new(
        patterns,
        globs.IsEmpty ? request.Glob ?? "*" : globs[0],
        request.Regex,
        NavigationTools.Cap(request.MaxResults, 100),
        request.Context,
        request.Unique,
        request.Root,
        request.Exclude,
        request.MatchesOnly,
        request.CountOnly,
        request.Containers,
        request.Word,
        request.MaxResults > 0,
        globs,
        request.Half);

    private Task<string> Scanned(TextQuery request, TextSearchRequest search, CancellationToken cancellationToken) => (request.Root, request.Half) switch
    {
        ({ Length: > 0 }, _) => TextSearchService.SearchOutsideAsync(search, cancellationToken),
        (_, { Length: > 0 }) => ScannedLoaded(request, search, cancellationToken),
        _ => context.WithRootAsync(
            request.Workspace,
            root => AbsoluteSearchScope.Foreign(search, entry => !PathBoundary.Contains(root, Path.GetFullPath(entry))) is { } outside
                ? AbsoluteSearchScope.SearchAsync(search, outside, cancellationToken)
                : TextSearchService.SearchUnderAsync(root, search, cancellationToken),
            () => ScannedLoaded(request, search, cancellationToken)),
    };

    private static Task<string> ScannedOutside(TextSearchRequest search, string foreign, CancellationToken cancellationToken) =>
        SearchHalf.Refusal(search.Half, foreign) is { } refused
            ? Task.FromResult(refused.Render())
            : AbsoluteSearchScope.SearchAsync(search, foreign, cancellationToken);

    private Task<string> ScannedLoaded(TextQuery request, TextSearchRequest search, CancellationToken cancellationToken) =>
        AbsoluteSearchScope.Foreign(search, context.OutsideEveryWorkspace) is { } foreign
            ? ScannedOutside(search, foreign, cancellationToken)
            : context.WithGlobbedWorkspaceAsync(
                request.Workspace,
                AbsoluteSearchScope.Entries(search),
                loaded => TextSearchService.SearchAsync(loaded, search, cancellationToken));

    private readonly record struct TextQuery(
            string? Text,
            string? Glob,
            string? Workspace,
            int MaxResults,
            bool Regex,
            int Context = 0,
            bool Unique = false,
            string? Root = null,
            string? Exclude = null,
            bool MatchesOnly = false,
            IReadOnlyList<string?>? Texts = null,
            bool CountOnly = false,
            bool Containers = false,
            bool Word = false,
            string?[]? Globs = null,
            string? TextAlias = null,
            string? GlobAlias = null,
            string? Half = null);

    private Task<string> Guarded(
string? workspace,
string path,
Func<LoadedWorkspace, Task<string>> action,
bool? semantic = null,
CancellationToken cancellationToken = default) =>
context.RejectWrite() is { } rejection
    ? Task.FromResult(rejection)
    : context.OutsideEveryWorkspace(path)
        ? context.WithUnboundWorkspaceAsync(workspace, action)
        : context.WithWorkspaceAsync(workspace, path, action, semantic ?? SourceFile.IsCSharp(path), cancellationToken);

    private static int Lines(int requested) => requested <= 0 ? 2000 : Math.Min(requested, 20000);

    private static async Task<Result<HashSet<string>>> TrackedAsync(
        string root,
        CancellationToken cancellationToken)
    {
        var listed = await GitMemo.DerivedAsync(
            new(root, ["--no-optional-locks", "-c", "core.quotePath=false", "ls-files", "--cached"]) { ReadsIndex = true },
            Tracked,
            static tracked => tracked.Sum(static path => path.Length),
            cancellationToken).ConfigureAwait(false);

        return listed.Answer;
    }

    private static HashSet<string> Tracked(string listed)
    {
        HashSet<string> tracked = [with(listed.AsSpan().Count('\n'), PathBoundary.Comparer)];

        foreach (var line in listed.AsSpan().EnumerateLines())
        {
            var path = line.Trim();

            if (!path.IsWhiteSpace())
                tracked.Add(Hosted(path));
        }

        return tracked;
    }

    private static string Hosted(ReadOnlySpan<char> path)
    {
        if (Path.DirectorySeparatorChar is '/' || !path.Contains('/'))
            return new string(path);

        var buffer = path.Length <= MaxStackPath ? stackalloc char[MaxStackPath] : new char[path.Length];
        var target = buffer[..path.Length];

        path.CopyTo(target);
        target.Replace('/', Path.DirectorySeparatorChar);

        return new string(target);
    }

    private const int MaxStackPath = 512;

    private static async Task<string> ListedAsync(
        LoadedWorkspace loaded,
        string glob,
        int maxResults,
        bool stamps,
        bool tracked,
        string? name,
        int depth,
        bool chosen,
        string? exclude,
        CancellationToken cancellationToken)
    {
        if (!tracked)
            return TextSearchService.FindFiles(loaded, glob, maxResults, stamps, null, name, depth, chosen, exclude);

        var known = await TrackedAsync(loaded.Root, cancellationToken).ConfigureAwait(false);

        return known.IsOk
            ? TextSearchService.FindFiles(loaded, glob, maxResults, stamps, known.Value!, name, depth, chosen, exclude)
            : known.Error!.Render();
    }

    private static async Task<string> ListedUnderAsync(
        string root,
        string glob,
        int maxResults,
        bool stamps,
        bool tracked,
        string? name,
        int depth,
        bool chosen,
        string? exclude,
        CancellationToken cancellationToken)
    {
        if (!tracked)
            return TextSearchService.FindFilesUnder(root, glob, maxResults, stamps, name, depth, chosen, null, exclude);

        var known = await TrackedAsync(root, cancellationToken).ConfigureAwait(false);

        return known.IsOk
            ? TextSearchService.FindFilesUnder(root, glob, maxResults, stamps, name, depth, chosen, known.Value!, exclude)
            : known.Error!.Render();
    }


    private static async Task<string> EditedAsync(
        LoadedWorkspace loaded,
        string path,
        FileService.EditRequest request,
        string? newText,
        FileService.TextEdit[]? edits,
        FileService.TextRow[]? rows,
        CancellationToken cancellationToken)
    {
        if ((request.Row is { Length: > 0 } || rows is { Length: > 0 }) && request.ToPath is not { Length: > 0 })
        {
            return Errors.Invalid(
                "row= and rows= address markdown table rows to MOVE, and no toPath= was passed",
                "pass toPath=<the other markdown file>, or edit the row in place with oldText=").Render();
        }

        if (request.ToPath is { Length: > 0 } moved)
        {
            return FileService.Colliding(edits ?? [], path, loaded.Root) is { } moving
                ? moving.Render()
                : await MovedAsync(loaded, path, moved, request, newText, edits, rows, cancellationToken).ConfigureAwait(false);
        }

        if (edits is not { Length: > 0 } batch)
        {
            return newText is null
                ? Errors.Blank("newText", "edits").Render()
                : Retained(await FileService.EditTextAsync(loaded, path, request, cancellationToken).ConfigureAwait(false), loaded.Root, path, request, null);
        }

        if (newText is not null || request.OldText is { Length: > 0 } || request.Section is { Length: > 0 } || request.Place is { Length: > 0 })
        {
            return Errors.Invalid(
                "edits= was passed together with a top-level oldText, newText, section or place, and the top-level edit would have been silently dropped",
                "put every edit in edits=, or send the single edit without edits=").Render();
        }

        return FileService.Colliding(batch, path, loaded.Root) is { } collision
            ? collision.Render()
            : await EditedBatchAsync(loaded, path, request, batch, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<string> EditedBatchAsync(LoadedWorkspace loaded, string path, FileService.EditRequest request, FileService.TextEdit[] edits, CancellationToken cancellationToken)
    {
        var taken = Taken(path, edits);
        var grouped = Grouped(loaded.Root, path, edits[..taken]);

        if (!grouped.IsOk)
            return grouped.Error!.Render();

        var result = await FileService.EditTextGroupedAsync(loaded, grouped.Value!, request, cancellationToken).ConfigureAwait(false);
        var answer = Answered(result, loaded.Root, path, request, edits);

        return result is { IsOk: true, Value: { } batch } && !answer.StartsWith("ERROR", StringComparison.Ordinal)
            ? Remaining(answer, edits.Length - taken, batch.Missed, request.DryRun, held => EditTools.Remember("edit_text", EditCarry(path, request, [.. held, .. edits.Skip(taken).Select(HeldEdits.Recounted)]), loaded.Root))
            : answer;
    }

    private static string Remaining(string answer, int later, IReadOnlyList<FileService.TextEdit> missed, bool dryRun, Func<IReadOnlyList<FileService.TextEdit>, string> remember) => (dryRun, later + missed.Count) switch
    {
        (_, 0) => answer,
        (false, _) => answer + "\n" + RetryNote.Unlanded(missed.Count, later) + "\nretryWith=" + remember(missed),
        _ => later is 0 ? answer : TrailingToken.Appended(answer, RetryNote.Unpreviewed(later, answer.Contains("\nretryWith=", StringComparison.Ordinal))),
    };

    private static async Task<string> MovedAsync(
    LoadedWorkspace loaded,
    string path,
    string toPath,
    FileService.EditRequest request,
    string? newText,
    FileService.TextEdit[]? edits,
    FileService.TextRow[]? rows,
    CancellationToken cancellationToken)
    {
        if (request.Row is { Length: > 0 } || rows is { Length: > 0 })
            return await RowMovedAsync(loaded, path, toPath, request, edits, rows, cancellationToken).ConfigureAwait(false);

        if (newText is not null || request.OldText is { Length: > 0 } || edits is { Length: > 0 })
        {
            return Errors.Invalid(
                "toPath moves a section and cannot be combined with newText, oldText or edits",
                "send the move as path=, section= and toPath= alone").Render();
        }

        if (request.Section is not { Length: > 0 })
        {
            return Errors.Invalid(
                "toPath moves a markdown section and no section= was passed",
                "pass section=\"## Open\" beside toPath=, or row=\"I286\" to move one table row, or use write_text to replace the whole file").Render();
        }

        return NavigationTools.Unwrap(
            await FileService.MoveSectionAsync(loaded, path, toPath, request, cancellationToken).ConfigureAwait(false));
    }

    private Task<string> ReadOneAsync(
        string path,
        FileService.ReadRequest request,
        bool whole,
        string? workspace,
        CancellationToken cancellationToken) =>
            ArchiveService.Entry(path) is { } entry
                ? ToolBoundary.RunAsync(() => ArchiveTextAsync(entry, request, cancellationToken))
                : ArchiveService.RelativeEntry(path)
                    ? RootedAsync(path, request, workspace, cancellationToken)
                    : whole && path.AsSpan().EndsWith(".cs", StringComparison.OrdinalIgnoreCase) && !Unhoused(path)
                        ? context.WithWorkspaceAsync(
                            workspace,
                            path,
                            async loaded => NavigationTools.Unwrap(
                                await OutlineService.OrTextAsync(loaded, path, request, cancellationToken).ConfigureAwait(false)),
                            cancellationToken: cancellationToken)
                        : Read(path, request, workspace, cancellationToken);

    private static Task<string> Archived(
            string archive,
            string? matcher,
            string?[]? globs,
            int maxResults,
            bool stamps,
            string? name,
            bool tracked,
            int depth,
            CancellationToken cancellationToken) =>
            (tracked, globs is { Length: > 0 }, depth) switch
            {
                (true, _, _) => Task.FromResult(Errors.Invalid(
                    "'tracked' was passed with an archive root=, and git tracks no archive entry",
                    "drop tracked=true to list the archive's entries").Render()),
                (_, true, _) => Task.FromResult(Errors.Invalid(
                    "'globs' was passed with an archive root=",
                    "pass one glob= to filter the archive's entries, or drop it to list them all").Render()),
                (_, _, not 0) => Task.FromResult(Errors.Invalid(
                    "'depth' was passed with an archive root=, and an archive's entries are listed whole, never folded",
                    "drop depth= to list the archive's entries, or pass glob=\"tools/**\" to keep one subtree").Render()),
                _ => ToolBoundary.RunAsync(async () => NavigationTools.Unwrap(await ArchiveService.ListAsync(
                    archive, matcher is { Length: > 0 } ? matcher : "**", NavigationTools.Cap(maxResults, 100), stamps, name, maxResults > 0, cancellationToken).ConfigureAwait(false))),
            };

    private async Task<string> ReadManyAsync(
        PluralPaths.Spilled spilled,
        FileService.ReadRequest request,
        bool whole,
        ReadSite site,
        string trailer,
        CancellationToken cancellationToken)
    {
        var paths = spilled.Taken;
        var rendered = new List<string>(paths.Length);
        var remaining = request.Range.Budget;

        for (var index = 0; index < paths.Length; index++)
        {
            var scoped = request with { Range = request.Range with { MaxChars = Math.Max(1, remaining) } };
            var answer = await ReadEntryAsync(paths[index], scoped, whole, site, cancellationToken).ConfigureAwait(false);

            rendered.Add(Entry(paths[index], answer));
            remaining -= answer.Length;

            if (remaining <= 0 && index < paths.Length - 1)
                return Batched(rendered, paths.Length + spilled.Overflow.Length, paths[index], ImmutableArray.Create(paths, index + 1, paths.Length - index - 1).AddRange(spilled.Overflow), site.Reference);
        }

        return Batched(rendered, paths.Length, string.Empty, [], site.Reference) + trailer;
    }

    private static string Entry(string path, string answer) => answer.StartsWith("ERROR", StringComparison.Ordinal)
    ? string.Create(CultureInfo.InvariantCulture, $"{(answer.Contains("DocumentNotFound", StringComparison.Ordinal) ? "NOT_FOUND" : "FAILED")} {path}\n{answer}")
    : string.Create(CultureInfo.InvariantCulture, $"{path}\n{answer}");

    private static string Batched(List<string> rendered, int requested, string clipped, ImmutableArray<string> unread, string? reference)
    {
        var response = new ResponseBuilder("read_text", string.Empty);

        response.Summary(rendered.Count, requested, "files", "maxChars=");

        foreach (var entry in rendered)
            response.Line(entry);

        if (clipped is { Length: > 0 })
        {
            response.Note(string.Create(
                CultureInfo.InvariantCulture,
                $"the shared maxChars budget ran out at {clipped} - paths=[\"{string.Join("\", \"", unread)}\"]{PluralPaths.Argument("ref", reference)} reads the rest in a second call"));
        }

        return response.ToString();
    }

    private const int MaxBatchedFiles = 25;

    private static Result<List<FileService.TextEditGroup>> Grouped(string root, string path, FileService.TextEdit[] edits)
    {
        var order = new List<FileService.TextEditGroup>(edits.Length);
        var byKey = new Dictionary<string, List<FileService.TextEdit>>(edits.Length, PathBoundary.Comparer);

        foreach (var edit in edits)
            Collect(byKey, order, root, edit.Path is { Length: > 0 } target ? target : path, edit);

        return Result.Ok(order);
    }

    private static void Collect(
        Dictionary<string, List<FileService.TextEdit>> byKey,
        List<FileService.TextEditGroup> order,
        string root,
        string target,
        FileService.TextEdit edit)
    {
        var key = PathGuard.Full(root, target);

        if (!byKey.TryGetValue(key, out var list))
        {
            list = [];
            byKey[key] = list;
            order.Add(new FileService.TextEditGroup(target, list));
        }

        list.Add(edit);
    }

    private static int Taken(string path, FileService.TextEdit[] edits) =>
        TouchesCSharp(path, edits) ? edits.Length : Math.Min(edits.Length, MaxBatchedFiles);

    private static bool TouchesCSharp(string path, FileService.TextEdit[]? edits) =>
    SourceFile.IsCSharp(path) || (edits ?? []).Any(edit => edit.Path is { Length: > 0 } target && SourceFile.IsCSharp(target));

    private const int MaxBatchedWrites = 25;

    private Task<string> WrittenOne(
        string? workspace,
        string? path,
        string? content,
        bool delete,
        bool recursive,
        string? reference,
        bool allowEmpty,
        string[]? usings,
        WriteOptions options,
        CancellationToken cancellationToken)
    {
        if (path is not { Length: > 0 } target)
            return Task.FromResult(Errors.Blank("path", "files").Render());

        if (reference is { Length: > 0 } from)
            return Restored(workspace, target, from, allowEmpty, options, cancellationToken);

        return delete
            ? Guarded(workspace, target, async loaded => Raced(loaded, [target], options.IfUnchangedSince) is { } raced
                ? await raced.ConfigureAwait(false)
                : NavigationTools.Unwrap(
                    await FileService.DeleteAsync(loaded, target, options.DryRun, options.Force, recursive, cancellationToken).ConfigureAwait(false)), cancellationToken: cancellationToken)
            : Written(workspace, target, content, allowEmpty, options, usings, cancellationToken);
    }

    private Task<string> WrittenMany(
    string? workspace,
    string? path,
    string? content,
    bool delete,
    bool allowEmpty,
    FileService.FileWrite[] files,
    WriteOptions options,
    string? heldRoot,
    IReadOnlyList<string>? usings,
    CancellationToken cancellationToken)
    {
        if (Refused(path, content, delete, allowEmpty, files) is { } refusal)
            return Task.FromResult(refusal.Render());

        var targets = Destinations(null, files);

        return Guarded(
            workspace,
            files[Math.Max(0, Array.FindIndex(files, file => !context.OutsideEveryWorkspace(file.Path)))].Path,
            async loaded => EditTools.Elsewhere(heldRoot, loaded.Root) ?? (ForeignEntry(loaded, files) is { } foreign
                ? foreign.Render()
                : Raced(loaded, targets, options.IfUnchangedSince) is { } raced
                    ? await raced.ConfigureAwait(false)
                    : await LandedManyAsync(loaded, await FileService.ImportedManyAsync(loaded, files, usings ?? [], cancellationToken).ConfigureAwait(false), options, usings, cancellationToken).ConfigureAwait(false)),
            files.Any(file => SourceFile.IsCSharp(file.Path)),
            cancellationToken);
    }

    private static async Task<string> LandedManyAsync(
        LoadedWorkspace loaded,
        FileService.FileWrite[] files,
        WriteOptions options,
        IReadOnlyList<string>? usings,
        CancellationToken cancellationToken) => Previewed(
            options.DryRun,
            await LandedWrites.GuardedAsync(
                loaded.Root,
                files,
                options.DryRun,
                () => FileService.WriteTextManyAsync(
                    loaded, files, options.DryRun, options.Force, options.AllowErrors, options.Verbose, options.AllowPolicy, options.Overwrite, cancellationToken),
                cancellationToken).ConfigureAwait(false),
            new EditTools.Carry("write_text", Array.ConvertAll(files, file => file.Path), Array.ConvertAll(files, file => file.Content), Usings: usings is null ? null : [.. usings], Forced: Array.ConvertAll(files, file => options.Force || file.Force), Overwrite: options.Overwrite),
            loaded.Root);

    private static TerseError? Refused(string? path, string? content, bool delete, bool allowEmpty, FileService.FileWrite[] files)
    {
        if (content is not null || delete || path is { Length: > 0 })
        {
            return Errors.Invalid(
                "files= was passed together with a top-level path, content or delete, and that write would have been silently dropped",
                "put every write in files=, or send the single write without files=");
        }

        if (files.Length > MaxBatchedWrites)
        {
            return Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"files carried {files.Length} entries, at most {MaxBatchedWrites} are written in one call"),
                string.Create(CultureInfo.InvariantCulture, $"send at most {MaxBatchedWrites} per call"));
        }

        var missing = Array.FindIndex(files, file => file.Path is not { Length: > 0 } || file.Content is null);

        if (missing >= 0)
        {
            return Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"'files' entry {missing + 1} carries no {(files[missing].Path is { Length: > 0 } ? "content" : "path")}"),
                files[missing].Path is { Length: > 0 } restored
                ? string.Create(CultureInfo.InvariantCulture, $"every entry needs both a path and its full new content; files= takes no ref= or delete= - restore that file on its own with write_text path=\"{restored}\" ref=HEAD, or remove it with write_text path=\"{restored}\" delete=true")
                : "every entry needs both a path and its full new content");
        }

        var empty = allowEmpty ? -1 : Array.FindIndex(files, file => file.Content.Length is 0);

        return empty < 0
            ? null
            : Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"'files' entry {empty + 1} - {files[empty].Path} - is empty, which would truncate the file"),
                "pass the full new content; to truncate deliberately pass allowEmpty=true, to remove the file pass delete=true");
    }

    private static string[]? Columned(string? columns) =>
        columns is { Length: > 0 }
            ? [.. columns.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)]
            : null;

    private Task<string> Restored(
        string? workspace,
        string path,
        string reference,
        bool allowEmpty,
        WriteOptions options,
        CancellationToken cancellationToken) => Guarded(workspace, path, async loaded => Raced(loaded, [path], options.IfUnchangedSince) is { } raced
            ? await raced.ConfigureAwait(false)
            : await RestoredAsync(loaded, path, reference, allowEmpty, options, cancellationToken).ConfigureAwait(false), cancellationToken: cancellationToken);

    private static async Task<string> RestoredAsync(
        LoadedWorkspace loaded,
        string path,
        string reference,
        bool allowEmpty,
        WriteOptions options,
        CancellationToken cancellationToken)
    {
        var relative = PositionFormat.Relative(loaded.Root, Path.IsPathRooted(path) ? path : Path.Combine(loaded.Root, path));
        var shown = await GitRunner.ShowAsync(loaded.Root, reference, relative, cancellationToken).ConfigureAwait(false);

        if (!shown.IsOk)
            return Unrestorable(shown.Error!, relative, reference);

        if (shown.Value is not { Length: > 0 } && !allowEmpty)
        {
            return Errors.Invalid(
                relative + " is empty at " + reference + ", so restoring it would truncate the file",
                "pass allowEmpty=true to restore it empty, or delete=true to remove it").Render();
        }

        return NavigationTools.Unwrap(await FileService.RestoreTextAsync(
            loaded, path, shown.Value!, options.DryRun, options.Force, options.AllowErrors, options.Verbose, options.AllowPolicy, cancellationToken).ConfigureAwait(false));
    }

    private static string Unrestorable(TerseError error, string relative, string reference) => RefRead.IsAbsent(error)
        ? Errors.Invalid(
            string.Create(CultureInfo.InvariantCulture, $"{relative} is ABSENT at {reference} - it was added after it, so there is no content to restore"),
            string.Create(CultureInfo.InvariantCulture, $"to return the file to its state at {reference}, delete it: write_text path=\"{relative}\" delete=true, plus force=true for a .cs file")).Render()
        : error.Render();

    private static async Task<string> RowMovedAsync(
        LoadedWorkspace loaded,
        string path,
        string toPath,
        FileService.EditRequest request,
        FileService.TextEdit[]? edits,
        FileService.TextRow[]? rows,
        CancellationToken cancellationToken)
    {
        if (request.OldText is { Length: > 0 } || request.Section is { Length: > 0 })
        {
            return Errors.Invalid(
                "row= and rows= move markdown table rows and cannot be combined with a top-level oldText or section",
                "send the move as path=, row= or rows=, toPath= and optionally newText= - edits= entries naming path= or OTHER files may ride along").Render();
        }

        if (Batched(request, rows) is { IsOk: false } refused)
            return refused.Error!.Render();

        var side = SideEdits(loaded.Root, path, toPath, edits);

        if (!side.IsOk)
            return side.Error!.Render();

        var (own, others) = BySource(loaded.Root, path, side.Value!);
        var moved = NavigationTools.Unwrap(rows is { Length: > 0 } batch
            ? await FileService.MoveRowsAsync(loaded, path, toPath, batch, own, request, cancellationToken).ConfigureAwait(false)
            : await FileService.MoveRowAsync(loaded, path, toPath, own, request, cancellationToken).ConfigureAwait(false));

        if (others is not { Count: > 0 } || moved.StartsWith("ERROR", StringComparison.Ordinal))
            return moved;

        var edited = await FileService.EditTextGroupedAsync(loaded, others, WithoutMove(request), cancellationToken).ConfigureAwait(false);

        return moved + "\n" + (edited.IsOk ? edited.Value!.Text : edited.Error!.Render());
    }

    private static Result<bool> Batched(FileService.EditRequest request, FileService.TextRow[]? rows)
    {
        if (rows is not { Length: > 0 })
            return Result.Ok(true);

        if (request.Row is { Length: > 0 })
        {
            return Result.Fail<bool>(Errors.Invalid(
                "rows= and row= were both passed, and the single row would have been silently dropped",
                "put every row in rows=, or send the single move without rows="));
        }

        if (rows.Length > MaxBatchedFiles)
        {
            return Result.Fail<bool>(Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"rows carried {rows.Length} entries, at most {MaxBatchedFiles} are moved in one call"),
                string.Create(CultureInfo.InvariantCulture, $"send at most {MaxBatchedFiles} per call")));
        }

        var blank = Array.FindIndex(rows, entry => entry.Row is not { Length: > 0 });

        return blank < 0
            ? Result.Ok(true)
            : Result.Fail<bool>(Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"'rows' entry {blank + 1} carries no row identifier"),
                "every entry needs the row's first cell, e.g. row=\"I286\""));
    }

    private TerseError? Foreign(string? workspace, string path)
    {
        if (!Path.IsPathRooted(path))
            return null;

        var full = Path.GetFullPath(path);
        var owner = context.Registry.All().FirstOrDefault(loaded => loaded.Contains(full));

        return owner is null || ResolvesTo(workspace, path, full) ? null : ForeignWrite(full, owner.Root);
    }

    private bool ResolvesTo(string? workspace, string path, string full)
    {
        var resolved = context.Registry.Resolve(workspace, path, semantic: false);

        if (!resolved.IsOk)
            return false;

        using var lease = resolved.Value!;

        return lease.Workspace.Contains(full);
    }

    private static TerseError ForeignWrite(string full, string root) => Errors.Invalid(
        string.Create(CultureInfo.InvariantCulture, $"'{full}' is inside the loaded workspace at {root}, not the one this call resolved to"),
        "send the write with workspace=<that solution's name>, so it goes through that workspace's own compile gate rather than around it");

    private TerseError? ForeignEntry(LoadedWorkspace loaded, FileService.FileWrite[] files)
    {
        foreach (var file in files)
        {
            if (!Path.IsPathRooted(file.Path))
                continue;

            var full = Path.GetFullPath(file.Path);

            if (!loaded.Contains(full) && context.Registry.All().FirstOrDefault(other => other.Contains(full)) is { } owner)
                return ForeignWrite(full, owner.Root);
        }

        return null;
    }

    private static TerseError? Refusable(TextQuery request)
    {
        if (request.MatchesOnly && !request.Regex)
        {
            return Errors.Invalid(
                "'matchesOnly' prints the matched span, and a literal query's span is the query itself, so every record would read back the text you passed",
                "drop matchesOnly=, pass countOnly=true for one count per file, or use search_regex where the matched span varies");
        }

        if (request.CountOnly && (request.MatchesOnly || request.Unique || request.Context > 0))
        {
            return Errors.Invalid(
                "'countOnly' answers one line per file with no matched text, so matchesOnly=, unique= and context= have nothing to act on",
                "drop countOnly= to read the matching lines, or drop matchesOnly=, unique= and context=");
        }

        if (request.CountOnly && request.Containers)
        {
            return Errors.Invalid(
                "'countOnly' answers one line per file with no matched line, so containers= has no hit to name a declaration for",
                "drop countOnly= to read the matching lines with their declarations, or drop containers=");
        }

        return null;
    }

    private static TerseError? Refused(string? section, int occurrence, bool headings, int maxLevel, string? columns, int cellChars)
    {
        if (occurrence > 0 && section is not { Length: > 0 })
        {
            return Errors.Invalid(
                "'occurrence' picks which section= to read, and no section was passed",
                "pass section=\"### Added\" beside it, or drop occurrence=");
        }

        if (maxLevel > 0 && !headings)
        {
            return Errors.Invalid(
                "'maxLevel' narrows the heading map, and headings=true was not passed",
                "pass headings=true beside it, or drop maxLevel=");
        }

        return cellChars > 0 ? Clamped(columns, cellChars) : null;
    }

    private Task<string> ManyAsync(
        ImmutableArray<string> globs,
        string? workspace,
        int maxResults,
        bool stamps,
        bool tracked,
        string? name,
        int depth,
        string? exclude,
        CancellationToken cancellationToken) =>
        context.WithRootAsync(
            workspace,
            early => ListedManyUnderAsync(early, globs, NavigationTools.Cap(maxResults, 100), stamps, tracked, name, depth, maxResults > 0, exclude, cancellationToken),
            () => context.WithGlobbedWorkspaceAsync(
                workspace,
                globs,
                loaded => ListedManyAsync(loaded, globs, NavigationTools.Cap(maxResults, 100), stamps, tracked, name, depth, maxResults > 0, exclude, cancellationToken)));

    private static async Task<string> ListedManyAsync(
        LoadedWorkspace loaded,
        IReadOnlyList<string> globs,
        int maxResults,
        bool stamps,
        bool tracked,
        string? name,
        int depth,
        bool chosen,
        string? exclude,
        CancellationToken cancellationToken)
    {
        if (!tracked)
            return TextSearchService.FindFilesMany(loaded, globs, maxResults, stamps, null, name, depth, chosen, exclude);

        var known = await TrackedAsync(loaded.Root, cancellationToken).ConfigureAwait(false);

        return known.IsOk
            ? TextSearchService.FindFilesMany(loaded, globs, maxResults, stamps, known.Value!, name, depth, chosen, exclude)
            : known.Error!.Render();
    }

    private static async Task<string> ListedManyUnderAsync(
        string root,
        IReadOnlyList<string> globs,
        int maxResults,
        bool stamps,
        bool tracked,
        string? name,
        int depth,
        bool chosen,
        string? exclude,
        CancellationToken cancellationToken)
    {
        if (!tracked)
            return TextSearchService.FindFilesManyUnder(root, globs, maxResults, stamps, null, name, depth, chosen, exclude);

        var known = await TrackedAsync(root, cancellationToken).ConfigureAwait(false);

        return known.IsOk
            ? TextSearchService.FindFilesManyUnder(root, globs, maxResults, stamps, known.Value!, name, depth, chosen, exclude)
            : known.Error!.Render();
    }

    private const int MinimumCellChars = 8;

    private static TerseError? Clamped(string? columns, int cellChars) => (columns, cellChars) switch
    {
        (not { Length: > 0 }, _) => Errors.Invalid(
            "'cellChars' bounds the cells of a column projection, and no columns= was passed",
            "pass columns=\"Finding,Tool\" beside it, or maxChars= to bound the whole response"),
        (_, < MinimumCellChars) => Errors.Invalid(
            string.Create(CultureInfo.InvariantCulture, $"cellChars={cellChars} is below the {MinimumCellChars} characters a clipped cell needs"),
            string.Create(CultureInfo.InvariantCulture, $"pass cellChars={MinimumCellChars} or more, or drop it to project the whole cell")),
        _ => null,
    };

    private const string StaleHelp = "The stamp= value read_text stamp=true returned. The write is refused when that file's last-write time is NEWER - another session rewrote it. It carries ONE file's stamp.";

    private static List<string> Targets(string path, FileService.TextEdit[]? edits, string? toPath = null)
    {
        var targets = new List<string>((edits?.Length ?? 0) + 2);

        Keep(targets, path);
        Keep(targets, toPath);

        foreach (var edit in edits ?? [])
            Keep(targets, edit.Path);

        return targets;
    }

    private static List<string> Destinations(string? path, FileService.FileWrite[]? files)
    {
        var targets = new List<string>((files?.Length ?? 0) + 1);

        Keep(targets, path);

        foreach (var file in files ?? [])
            Keep(targets, file.Path);

        return targets;
    }

    private static Task<string>? Raced(LoadedWorkspace loaded, IReadOnlyList<string> targets, string? ifUnchangedSince) =>
        FileService.Moved(loaded, targets, ifUnchangedSince) is { } conflict
            ? Task.FromResult(conflict.Render())
            : null;

    private static void Keep(List<string> targets, string? candidate)
    {
        if (candidate is { Length: > 0 } own && !targets.Exists(existing => string.Equals(existing, own, StringComparison.OrdinalIgnoreCase)))
            targets.Add(own);
    }

    private static TerseError? RefusedRanges(string?[]? ranges, int startLine, int endLine, int tail, bool headings, string? columns, string? section)
    {
        if (ranges is not { Length: > 0 })
            return null;

        if ((startLine, endLine, tail) is not ( <= 0, <= 0, <= 0))
        {
            return Errors.Invalid(
                "'ranges' already names every line to read, and startLine=, endLine= or tail= was passed beside it",
                "pass ranges=[\"42\", \"101-102\"] on its own, or drop it and read the one range");
        }

        if (headings || columns is { Length: > 0 } || section is { Length: > 0 })
        {
            return Errors.Invalid(
                "'ranges' reads line ranges, and headings=, section= and columns= answer about structure instead",
                "pass ranges= on its own, or drop it and keep the markdown view you asked for");
        }

        return null;
    }

    private static Result<List<FileService.TextEditGroup>> SideEdits(string root, string path, string toPath, FileService.TextEdit[]? edits)
    {
        if (edits is not { Length: > 0 })
            return Result.Ok(new List<FileService.TextEditGroup>());

        if (edits.Length > MaxBatchedFiles)
        {
            return Result.Fail<List<FileService.TextEditGroup>>(Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"edits carried {edits.Length} entries, at most {MaxBatchedFiles} are applied in one call"),
                string.Create(CultureInfo.InvariantCulture, $"split it into smaller calls of at most {MaxBatchedFiles} entries")));
        }

        var pathless = Array.FindIndex(edits, entry => entry.Path is not { Length: > 0 });

        if (pathless >= 0)
        {
            return Result.Fail<List<FileService.TextEditGroup>>(Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"edits[{pathless}] carries no path, and beside row= or rows= every edits entry must name its own file"),
                "give the entry its own path=, or send it as a separate edit_text call"));
        }

        var moved = Array.FindIndex(edits, entry => SamePath(root, entry.Path!, toPath));

        if (moved >= 0)
        {
            return Result.Fail<List<FileService.TextEditGroup>>(Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"edits[{moved}] targets '{edits[moved].Path}', which the row move itself rewrites"),
                "fold the change into that row's newText=, or send the edit as a separate edit_text call"));
        }

        return Grouped(root, path, edits);
    }

    private static bool SamePath(string root, string first, string second) =>
        PathBoundary.Comparer.Equals(Full(root, first), Full(root, second));

    private static string Full(string root, string path) =>
        Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(root, path));

    private static FileService.EditRequest WithoutMove(FileService.EditRequest request) =>
        request with { OldText = string.Empty, NewText = string.Empty, Row = null, ToPath = null };

    private Task<string> Replayed(string token, string? workspace, string? path, string? supplied, string[]? usings, WriteOptions options, CancellationToken cancellationToken) =>
        EditTools.Held(token, "write_text") switch
        {
            null => Task.FromResult(EditTools.Unknown(token, "write_text")),
            { Targets.Count: > 1 } many => ReplayedMany(many, workspace, path, supplied, usings, options, cancellationToken),
            var one => ReplayedOne(one, workspace, path, supplied, usings, options, cancellationToken),
        };

    private static string Entry(IReadOnlyList<string> values) => values is [var only, ..] ? only : string.Empty;

    private static Result<ImmutableArray<string>> Globbed(TextQuery request) =>
        request.Globs is { Length: > 0 } globs
            ? PluralPaths.Combine(request.Glob, globs, "paths")
            : Result.Ok(ImmutableArray<string>.Empty);

    private static string ListedOutside(string directory, string? matcher, string?[]? globs, int maxResults, bool stamps, string? name, int depth, string? exclude)
    {
        if (globs is not { Length: > 0 })
            return NavigationTools.Unwrap(TextSearchService.FindFilesOutside(directory, matcher ?? string.Empty, NavigationTools.Cap(maxResults, 100), stamps, name, depth, maxResults > 0, exclude));

        var combined = PluralPaths.Combine(matcher, globs, "globs");

        return combined.IsOk
            ? NavigationTools.Unwrap(TextSearchService.FindFilesManyOutside(directory, combined.Value, NavigationTools.Cap(maxResults, 100), stamps, name, depth, maxResults > 0, exclude))
            : combined.Error!.Render();
    }

    private static Result<(int Start, int End)> Lined(string? lines, int startLine, int endLine, int tail, string?[]? ranges)
    {
        if (lines is null)
            return Result.Ok((startLine, endLine));

        if ((startLine, endLine, tail) is not ( <= 0, <= 0, <= 0) || ranges is { Length: > 0 })
        {
            return Result.Fail<(int Start, int End)>(Errors.Invalid(
                "'lines' already names the range to read, and startLine=, endLine=, tail= or ranges= was passed beside it",
                "pass lines=\"40-200\" on its own, or drop it and keep the other form"));
        }

        var parsed = FileService.ParseSpans([lines]);

        return parsed.Value is [var span]
            ? Result.Ok((span.Start, span.End))
            : Result.Fail<(int Start, int End)>(Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"'lines' value '{lines}' is not a line or a line range"),
                "pass lines=\"42\" for one line or lines=\"40-200\" for a range, 1-based, with the end not before the start"));
    }

    private static async Task<string> ArchiveTextAsync(ArchiveService.ArchiveEntryPath entry, FileService.ReadRequest request, CancellationToken cancellationToken) =>
            NavigationTools.Unwrap(await ArchiveService.ReadAsync(entry, request, cancellationToken).ConfigureAwait(false));

    private Task<string> RootedAsync(string path, FileService.ReadRequest request, string? workspace, CancellationToken cancellationToken) =>
            context.WithRootAsync(
                workspace,
                root => ArchiveService.Entry(path, root) is { } entry
                    ? ArchiveTextAsync(entry, request, cancellationToken)
                    : Read(path, request, workspace, cancellationToken),
                () => context.WithWorkspaceAsync(
                    workspace,
                    path,
                    loaded => ArchiveService.Entry(path, loaded.Root) is { } entry
                        ? ArchiveTextAsync(entry, request, cancellationToken)
                        : UnwrappedAsync(FileService.ReadTextAsync(loaded, path, request, cancellationToken)),
                    semantic: false,
                    cancellationToken));

    private const string TextOnCSharp = "NOTE a .cs text edit is compile-gated without force=true; replace_symbol_body or add_member addresses one member with no anchor to re-send";

    private static string Previewed(bool dryRun, Result<string> result, EditTools.Carry carry, string root) =>
        dryRun && Landing(result) is { } preview && carry.Payloads is { Length: > 0 } payloads
            ? preview + "\nretryWith=" + RejectedEdits.Remember(root, "write_text", carry.Targets ?? [], payloads, forced: carry.Forced, overwrite: carry.Overwrite) + " applies this preview"
            : EditTools.Carried(result, carry with { Preview = dryRun }, root);

    private static string? Landing(Result<string> result) => result is { IsOk: true, Value: { } preview } && Lands(preview) ? preview : null;

    private static bool UnforcedEdit(bool forced, string target, FileService.TextEdit[]? edits) =>
        !forced && TouchesCSharp(target, edits) && Array.TrueForAll(edits ?? [], edit => !edit.Force);

    private static bool UnforcedWrite(bool forced, string? path, FileService.FileWrite[]? files) =>
        !forced && (SourceFile.IsCSharp(path.AsSpan()) || Array.Exists(files ?? [], file => !file.Force && SourceFile.IsCSharp(file.Path)));

    internal static bool Lands(string preview) =>
        !RollbackLine.Any(preview) && !preview.StartsWith("0 files changed", StringComparison.Ordinal);

    private static FileService.FileWrite[] Replays(RejectedEdit held)
    {
        var files = new FileService.FileWrite[held.Targets.Count];

        for (var index = 0; index < files.Length; index++)
        {
            files[index] = new FileService.FileWrite(held.Targets[index], held.Payloads[index], held.Forced is { } forced && index < forced.Count && forced[index]);
        }

        return files;
    }

    private Task<string> ReplayedOne(RejectedEdit held, string? workspace, string? path, string? supplied, string[]? usings, WriteOptions options, CancellationToken cancellationToken)
    {
        var target = path is { Length: > 0 } named ? named : Entry(held.Targets);
        var content = WriteRetry.WithUsings(supplied is { Length: > 0 } ? supplied : Entry(held.Payloads), usings is { Length: > 0 } ? usings : [.. held.Usings]);
        var replay = options with { Force = HeldWrite.Force(options.Force, path, held), Overwrite = HeldWrite.Overwrite(options.Overwrite, path, held) };

        if (target.Length is 0)
            return Task.FromResult(Errors.Blank("path").Render());

        return Guarded(workspace, target, async loaded => EditTools.Elsewhere(held.Root, loaded.Root)
            ?? (Raced(loaded, [target], replay.IfUnchangedSince) is { } raced
                ? await raced.ConfigureAwait(false)
                : Previewed(
                    replay.DryRun,
                    await LandedWrites.GuardedAsync(
                        loaded.Root,
                        [new FileService.FileWrite(target, content)],
                        replay.DryRun,
                        () => FileService.WriteTextAsync(
                            loaded, target, content, replay.DryRun, replay.Force, replay.AllowErrors, replay.Verbose, replay.AllowPolicy, replay.Overwrite, cancellationToken),
                        cancellationToken).ConfigureAwait(false),
                    new EditTools.Carry("write_text", [target], [content], Usings: usings, Forced: [replay.Force], Overwrite: replay.Overwrite),
                    loaded.Root)),
            cancellationToken: cancellationToken);
    }

    private static Task<string> Noted(Task<string> answer, bool unforced, string tool, bool verbose) => unforced ? NotedAsync(answer, tool, verbose) : answer;

    private static async Task<string> NotedAsync(Task<string> answer, string tool, bool verbose)
    {
        var text = await answer.ConfigureAwait(false);

        return text.StartsWith("ERROR", StringComparison.Ordinal) || !(verbose || OfferMemo.First(tool, TextOnCSharp)) ? text : TrailingToken.Appended(text, TextOnCSharp);
    }

    private static EditTools.Carry EditCarry(string path, FileService.EditRequest request, FileService.TextEdit[]? edits)
    {
        var held = edits is { Length: > 0 } batch
            ? Array.ConvertAll(batch, edit => edit with { Path = edit.Path is { Length: > 0 } own ? own : path, Force = edit.Force || request.Force })
            : [new FileService.TextEdit(request.OldText, request.NewText, request.Section, request.Occurrence, path, request.Place, request.Force, request.ReplaceAll)];

        return new EditTools.Carry(
            "edit_text",
            Array.ConvertAll(held, edit => edit.Path ?? path),
            Array.ConvertAll(held, edit => edit.NewText ?? string.Empty),
            Usings: request.Usings is { Count: > 0 } usings ? [.. usings] : null,
            Edits: held);
    }

    private static string Retained(Result<string> result, string root, string path, FileService.EditRequest request, FileService.TextEdit[]? edits) =>
        (result.IsOk, request) switch
        {
            (true, { DryRun: true, ToPath: null or "" }) => EditTools.Carried(result, EditCarry(path, request, edits) with { Preview = true }, root),
            (true, _) => result.Value!,
            _ => EditTools.Carried(result, EditCarry(path, request, edits), root),
        };

    private Task<string> Reedited(
        string token,
        string? workspace,
        FileService.EditRequest request,
        Func<string, IReadOnlyList<FileService.TextEdit>, Result<FileService.TextEdit[]>> corrected,
        CancellationToken cancellationToken)
    {
        if (EditTools.Held(token, "edit_text") is not { Edits: { Count: > 0 } held } edit)
            return Task.FromResult(EditTools.Unknown(token, "edit_text"));

        var edits = corrected(edit.Root, held);

        if (edits is not { IsOk: true, Value: { } merged })
            return Task.FromResult(edits.Error?.Render() ?? string.Empty);

        var replay = request with { Usings = request.Usings ?? edit.Usings };

        return Guarded(
            workspace,
            edit.Targets[0],
            async loaded => EditTools.Elsewhere(edit.Root, loaded.Root)
                ?? HeldReplacement.Noted(await EditReplay.ReplayedAsync(loaded.Root, merged, pending => EditedAsync(loaded, edit.Targets[0], replay, null, pending, null, cancellationToken), cancellationToken).ConfigureAwait(false), held, merged),
            true,
            cancellationToken);
    }

    private Task<string> ReplayedMany(RejectedEdit held, string? workspace, string? path, string? supplied, string[]? usings, WriteOptions options, CancellationToken cancellationToken)
    {
        if (path is { Length: > 0 } || supplied is { Length: > 0 })
        {
            return Task.FromResult(Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"retryWith holds {held.Targets.Count} files, so a single path= or content= cannot say which one it corrects"),
                "retry with the token alone - plus usings= or allowErrors=true - or beside files= with only the corrected files").Render());
        }

        var imports = usings is { Length: > 0 } ? usings : held.Usings;

        return WrittenMany(workspace, null, null, false, false, Replays(held), options with { Overwrite = options.Overwrite || held.Overwrite }, held.Root, imports, cancellationToken);
    }

    private readonly record struct StageArguments(string? Path, string? Content, string? Reference, bool Unstageable);

    private Task<string> Staging(string? workspace, StageArguments arguments, WriteOptions options, CancellationToken cancellationToken) => (arguments.Path, arguments.Content, arguments.Reference, arguments.Unstageable) switch
    {
        ({ Length: > 0 } target, { } text, null or "", false) => Guarded(workspace, target, loaded => IndexWrite.StageAsync(new StageRequest(loaded, target, text, options.DryRun, options.Verbose, options.AllowPolicy), cancellationToken), false, cancellationToken),
        ({ Length: > 0 } target, null, { Length: > 0 } from, false) => Guarded(workspace, target, loaded => IndexWrite.UnstageAsync(loaded.Root, target, from, cancellationToken), false, cancellationToken),
        _ => Task.FromResult(Errors.Invalid(
            "stage=true writes ONE path's content= to the index, or with ref= resets its index entry - not both, and not beside files=, delete= or retryWith=",
            "pass path= with content= to stage that text, or path= with ref=HEAD to unstage it").Render()),
    };

    private bool Unbound(string path, WriteOptions options) =>
        options.IfUnchangedSince is null && context.Registry.All().Count == 0 && Unhoused(path);

    private static (IReadOnlyList<FileService.TextEdit> Own, List<FileService.TextEditGroup> Others) BySource(string root, string path, List<FileService.TextEditGroup> groups) =>
        (groups.Find(group => SamePath(root, group.Path, path)).Edits ?? [], groups.FindAll(group => !SamePath(root, group.Path, path)));

    private readonly record struct ReadSite(string? Workspace, string? Reference);

    private Task<string> ReadEntryAsync(string path, FileService.ReadRequest request, bool whole, ReadSite site, CancellationToken cancellationToken) =>
        site.Reference is { Length: > 0 } reference
            ? context.WithWorkspaceAsync(site.Workspace, path, loaded => RefRead.TextAsync(loaded, path, reference, request, whole, cancellationToken), semantic: false, cancellationToken)
            : ReadOneAsync(path, request, whole, site.Workspace, cancellationToken);

    private static TerseError? Unreplayable(string? path, string? ifUnchangedSince) => (path is { Length: > 0 }, ifUnchangedSince is { Length: > 0 }) switch
    {
        (false, false) => null,
        (true, false) => Ignored("path"),
        (false, true) => Ignored("ifUnchangedSince"),
        _ => Ignored("path and ifUnchangedSince"),
    };

    private static TerseError Ignored(string named) => Errors.Invalid(
        named + " cannot ride beside retryWith= - the token replays the file it was issued for and checks no stamp, so the argument would be ignored",
        "drop " + named + " to replay the token as issued, or send the edit again without retryWith= to target another file or guard it with a stamp");

    private static string Answered(Result<FileService.BatchAnswer> result, string root, string path, FileService.EditRequest request, FileService.TextEdit[] edits) => result switch
    {
        { IsOk: true, Value: { Landed: 0 } nothing } when request.DryRun => nothing.Text,
        { IsOk: true, Value: { } batch } => Retained(Result.Ok(batch.Text), root, path, request, edits),
        _ => Retained(Result.Fail<string>(result.Error!), root, path, request, edits),
    };
}
