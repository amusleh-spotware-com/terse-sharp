using System.Text.Json.Nodes;
using ModelContextProtocol.Server;

namespace TerseSharp.Server.Tools;

[McpServerToolType]
public sealed class WorkspaceTools(ToolContext context, ReplayGate replay)
{
    [McpServerTool(Name = "load_workspace")]
    [Description("Load a .sln/.slnx/.slnf/.csproj into memory. Call once per solution; every other tool needs it. Pass no path to auto-discover from the current directory, a directory to load the one solution directly in it, or discover=true to list what a directory contains without loading it. External edits are picked up automatically, so reload=true is only for a change the server cannot see, or to re-run a load an identical earlier call answered, which is otherwise replayed. On a multi-targeted solution, targetFramework picks the framework every semantic tool answers from, and configuration=Release the code Release alone compiles; loading the same solution under a different one replaces the first, and replace=true unloads every OTHER loaded solution once this one loads, so later calls need no workspace=. A load ends with compilations=cold when nothing is realized yet, and the first semantic call that realizes them reports how long that took. It also warns when the PreToolUse guard or the skill is not installed.")]
    public Task<string> LoadWorkspace(
        [Description("Path to the solution or project, or a directory holding exactly one - a .slnx or .sln beside its own .slnf counts as one, as does App.sln beside App.Mac.slnx. Empty = discover upwards from the working directory.")] string? path = null,
        [Description("Discard the in-memory solution and read it from disk again. Generation counters carry over and the undo history is cleared. It always runs, so it is also the escape from a replayed answer.")] bool reload = false,
        [Description("Target framework to evaluate a multi-targeted project as, e.g. net11.0. Empty lets MSBuild pick, and the answering framework stays implicit.")] string? targetFramework = null,
        [Description("List the MSBuild messages the load reported, not just their count. Default false.")] bool verbose = false,
        [Description("List every .slnx/.sln/.slnf/.csproj under path without loading anything. Use before the first load when you do not know what a repository contains.")] bool discover = false,
        [Description("Max candidates when discover=true (100).")] int maxResults = 0,
        [Description("Unload every other loaded solution after this one loads. Default false keeps them.")] bool replace = false,
        [Description("Short handle later calls pass as workspace=; refused while another loaded solution holds it.")] string? name = null,
        [Description("Build configuration to evaluate every project as, e.g. Release. Empty keeps each project's own default, usually Debug.")] string? configuration = null,
        CancellationToken cancellationToken = default) =>
        replay.ReplayedAsync(
            "load_workspace",
            ReplayGate.Key("load_workspace", path, targetFramework, verbose.ToString(), discover.ToString(), maxResults.ToString(CultureInfo.InvariantCulture), replace.ToString(), name, configuration),
            reload,
            () => ToolBoundary.RunAsync(async () =>
            {
                if (discover)
                    return WorkspaceDiscovery.Discover(path ?? Directory.GetCurrentDirectory(), NavigationTools.Cap(maxResults, 100));

                var resolved = await TargetAsync(path, cancellationToken).ConfigureAwait(false);

                if (resolved.Error is { } error)
                    return error.Render();

                var target = resolved.Value!;

                if (name is { Length: > 0 } && context.Registry.AliasHolder(name, target) is { } holder)
                    return Errors.WorkspaceNameTaken(name, holder).Render();

                if (!reload && await LoadAdmission.RefusalAsync(context.Registry, target, cancellationToken).ConfigureAwait(false) is { } refusal)
                    return refusal;

                var before = context.Served();

                var axes = new LoadAxes(targetFramework, configuration);
                var result = reload
                    ? await context.Registry.ReloadAsync(target, axes, cancellationToken).ConfigureAwait(false)
                    : await context.Registry.LoadAsync(target, axes, cancellationToken).ConfigureAwait(false);

                var rendered = await AssetBanner.RefreshedAsync(Render(context.Registry, result, verbose) + Aliased(name, result) + Replaced(replace, result) + WorkspaceDiscovery.HostSkippedLine(path) + RoslynGapLine(), Path.GetDirectoryName(result.SolutionPath), cancellationToken).ConfigureAwait(false);

                await context.AnnounceAsync(before, cancellationToken).ConfigureAwait(false);
                context.Prepare();

                return rendered;
            }),
            cancellationToken);

    private string Replaced(bool replace, WorkspaceLoadResult result)
    {
        if (!replace)
            return string.Empty;

        if (result.ProjectCount is 0)
            return "\nreplace=true - nothing unloaded, because this load produced no project";

        var others = context.Registry.All()
            .Select(workspace => workspace.SolutionPath)
            .Where(path => !string.Equals(Path.GetFullPath(path), Path.GetFullPath(result.SolutionPath), PathBoundary.Comparison))
            .ToArray();

        var unloaded = others.Where(path => context.Registry.Unload(path)).Select(Path.GetFileName).ToArray();

        return unloaded.Length is 0
            ? "\nreplace=true - no other workspace was loaded"
            : "\nreplace=true - unloaded " + string.Join(", ", unloaded);
    }

    [McpServerTool(Name = "list_workspaces", ReadOnly = true)]
    [Description("List loaded workspaces with their git branch and worktree, so you can disambiguate several checkouts of one repo. The solution path is absolute here, because it is what unload_workspace takes.")]
    public Task<string> ListWorkspaces() =>
    ToolBoundary.RunAsync(async () =>
    {
        await context.ReadyAsync().ConfigureAwait(false);

        var all = context.Registry.All();
        var response = new ResponseBuilder("list_workspaces", string.Empty);

        response.Summary(all.Count, all.Count, "workspaces");

        foreach (var workspace in all)
        {
            response.Line(Describe(workspace, relative: false));

            if (await SiblingSolutions.WarningAsync(workspace, CancellationToken.None).ConfigureAwait(false) is { } subset)
                response.Line("  " + subset);
        }

        if (all.Count is 0 && context.PreloadFailure is { } failure)
            response.Note("the startup preload failed: " + failure);

        return response.ToString();
    });

    [McpServerTool(Name = "unload_workspace", Destructive = true)]
    [Description("Unload a workspace and release its MSBuild file locks so an external build can run. path= resolves the way workspace= does on every other tool - the absolute solution path list_workspaces prints, the short one workspace_status and load_workspace print, the solution file name or stem, or the worktree name - but never by a fragment of the path, and refuses when two loaded workspaces answer to it. A name no loaded workspace answers to says not loaded and lists the loaded solution paths. Analyzer and source-generator assemblies are loaded from a shadow copy, so a project's own output is never mapped; any assembly that did end up mapped is still reported, because only restarting the server releases those.")]
    public Task<string> UnloadWorkspace(
[Description("Solution or project path to unload, or its file name, stem or worktree name.")] string? path = null,
[Description("Alias for path.")] string? workspace = null,
CancellationToken cancellationToken = default) =>
Aliases.Clash(new ParameterSpelling("path", path), new ParameterSpelling("workspace", workspace)) is { } clash ? Task.FromResult(clash) : (path ?? workspace) is { Length: > 0 } target
    ? ToolBoundary.RunAsync(async () =>
    {
        await context.ReadyAsync().ConfigureAwait(false);

        var resolved = Resolved(target);

        if (!resolved.IsOk)
            return resolved.Error!.Render();

        var solution = resolved.Value!;
        var mapped = Mapped(solution);
        var response = new ResponseBuilder("unload_workspace", target);
        var before = context.Served();

        response.Note(context.Registry.Unload(solution) ? "unloaded" : NotLoaded());

        AppendMapped(response, mapped);

        await context.AnnounceAsync(before, cancellationToken).ConfigureAwait(false);

        return response.ToString();
    })
    : Task.FromResult(Errors.Blank("path").Render());

    private string[] Mapped(string target)
    {
        foreach (var loaded in context.Registry.All())
        {
            if (string.Equals(Path.GetFullPath(loaded.SolutionPath), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
                return MappedAnalyzers.Of(loaded.Solution, loaded.Root);
        }

        return [];
    }

    private static void AppendMapped(ResponseBuilder response, string[] mapped)
    {
        if (mapped.Length is 0)
            return;

        response.Note(string.Create(
            CultureInfo.InvariantCulture,
            $"WARNING {mapped.Length} analyzer or source-generator assembly(ies) this workspace loaded are still mapped into this server process (pid {Environment.ProcessId}) and an external build that copies over them will fail MSB3027; only restarting the server releases them"));

        foreach (var assembly in mapped)
            response.Line(assembly);
    }

    [McpServerTool(Name = "workspace_status", ReadOnly = true)]
    [Description("Report a loaded workspace: solution, git worktree and branch, project and document counts, load time, any project that failed to load, and - when a tool profile or the loaded workspaces' own file kinds narrow the surface - which tools are advertised. With several loaded and no workspace=, one line per workspace instead. It also warns, without verbose=true, when the PreToolUse guard or the skill is not installed, because an absent guard is what lets an agent answer with Read, Grep or dotnet build, and when a document's in-memory text no longer matches disk - the case where every other read answers from text that is gone. verbose=true adds the doctor self-checks, the memory every live terse server holds, and the in-sync count, so diagnosing terse needs no shell-out. tools=true prices EVERY advertised tool's schema, so a description edit is measured in one call instead of a build-and-test round. guard=\"<command>\" answers what the PreToolUse guard would do with that shell command, executing NOTHING; pass guards=[...] to judge up to 10 commands in ONE call. Replaces one call per command.")]
    public Task<string> WorkspaceStatus(
            [Description("Workspace or worktree name.")] string? workspace = null,
            [Description("List the MSBuild messages the load reported, and the roslyn, assets, guard coverage, memory, retired, shadow and phases self-checks. Default false.")] bool verbose = false,
            [Description("Price every advertised tool's whole schema - name, description and parameters - one line per tool in tokens, descending, plus a working-tree estimate for tools whose source differs or passes the cap. Default false.")] bool tools = false,
            [Description("A shell command to judge against the PreToolUse guard, e.g. \"grep -rn TODO src\". Answers ALLOWED or DENIED with the reason and the call that replaces it, and NOTHING is executed - which is the only way to triage a destructive command. Answered alone, in the workspace's own directory.")] string? guard = null,
            [Description("Several shell commands judged in ONE call, at most 10, one ALLOWED or DENIED line each in input order with the call that replaces it; verbose=true adds each reason. Combines with guard, taken first; a blank or 11th entry is refused by name. NOTHING is executed.")] string?[]? guards = null,
            CancellationToken cancellationToken = default) => Judging(guard, guards) && context.LoadingRoot(workspace) is { } loading
    ? Task.FromResult(Judged(guard, guards, loading, verbose))
    : Unhinted(workspace, verbose, tools, guard, guards) && context.Registry.All().Count > 1
        ? EachLoadedAsync(cancellationToken)
        : context.WithWorkspaceAsync(
            workspace,
            null,
            async loaded => Judging(guard, guards)
                ? Judged(guard, guards, loaded.Root, verbose)
                : await AssetBanner.RefreshedAsync(await RenderStatusAsync(loaded, verbose, tools, context.Surface, await context.AdvertisedAsync(cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false), loaded.Root, cancellationToken).ConfigureAwait(false),
            cancellationToken: cancellationToken);

    [McpServerTool(Name = "list_projects", ReadOnly = true)]
    [Description("List the projects of a loaded workspace: name, language, document count. The name is what build, run_tests, list_tests and clean accept as project=. properties=\"IsTestProject,TargetFramework\" adds each project's EVALUATED value to its line, so 'which projects set X' is ONE call, a Directory.Build.props value is answered rather than missed, and an undefined one reads (unset). path=<file> answers the opposite question - which project compiles that file, and whether an edit to it would be compile-gated; the two are refused together. For a solution that is NOT loaded, call solution_projects path=<solution> instead - it answers from the file and loads nothing.")]
    public Task<string> ListProjects(
    [Description("Workspace or worktree name.")] string? workspace = null,
    [Description("Keep only projects whose name contains this text.")] string? filter = null,
    [Description("A file to answer about instead of listing: names the project that compiles it, or says no project does.")] string? path = null,
    [Description("Comma-separated MSBuild property names, e.g. IsTestProject,TargetFramework. Each line gains name=value from the evaluated set, (unset) where none is defined. Refused beside path=.")] string? properties = null,
    CancellationToken cancellationToken = default) =>
    (path, properties) is ({ Length: > 0 }, { Length: > 0 })
        ? Task.FromResult(Errors.Invalid(
            "path= names the one project that compiles a file, and properties= answers about every project - they are different questions",
            "call list_projects path=<file> on its own, then list_projects properties=<names> for the evaluated values").Render())
        : context.WithWorkspaceAsync(
            workspace,
            path,
            loaded => Listed(loaded, filter, path, Requested(properties), cancellationToken),
            cancellationToken: cancellationToken);

    private async Task<string> RenderStatusAsync(
                LoadedWorkspace workspace,
                bool verbose,
                bool tools,
                ToolSurface surface,
                WorkspaceMarkup served,
                CancellationToken cancellationToken)
    {
        var response = new ResponseBuilder("workspace_status", workspace.SolutionPath).Verbose(verbose);
        var divergence = await WorkspaceDivergence.FindAsync(workspace, cancellationToken).ConfigureAwait(false);

        response.Note(Describe(workspace, relative: !verbose));
        response.Note(Counts(workspace, verbose));

        if (Doctor.RoslynGap() is { } gap)
            response.Note(gap);

        AppendSync(response, workspace.Sync, verbose);
        AppendRestore(response, UnrestoredProjects.Find(workspace.Solution));
        AppendRestored(response, [.. workspace.Load.Unrestored.Where(UnrestoredProjects.AssetsPresent)]);

        if (WorkspaceDivergence.Describe(divergence, verbose) is { } diverged)
            response.Note(diverged);

        if (await SiblingSolutions.WarningAsync(workspace, cancellationToken).ConfigureAwait(false) is { } subset)
            response.Note(subset);

        if (await PolicyFiles.DescribeAsync(workspace.Root, cancellationToken).ConfigureAwait(false) is { } policy)
            response.Note(policy);

        if (LingeringServers.Warning() is { } lingering)
            response.Note(lingering);

        if (InstalledVersion.Notice() is { } installed)
            response.Note(installed);

        if (CrashLog.Warning() is { } crashed)
            response.Note(crashed);

        await AppendRazorAsync(response, workspace, verbose, cancellationToken).ConfigureAwait(false);
        AppendMappedAnalyzers(response, workspace, verbose);

        if (ToolProfile.Describe(surface, served) is { } profile)
            response.Note(profile);

        if (AdvertisedCost.Describe(verbose) is { } cost)
            response.Note(cost);

        if (tools && AdvertisedCost.PerTool() is { } priced)
            response.Note(priced);

        if (tools && await AdvertisedCost.EstimatedAsync(workspace.Solution, cancellationToken).ConfigureAwait(false) is { } estimated)
            response.Note(estimated);

        if (verbose)
            response.Note(workspace.Indexes.Describe());

        AppendLoadDiagnostics(response, workspace.Load, verbose);
        await AppendSelfChecksAsync(response, workspace, verbose, cancellationToken).ConfigureAwait(false);
        response.Note(Version());

        return response.ToString();
    }

    private static string Counts(LoadedWorkspace workspace, bool verbose)
    {
        var counts = verbose
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"documents={workspace.Load.DocumentCount} loadMs={workspace.Load.ElapsedMilliseconds} failures={workspace.Load.Failures.Count} warnings={workspace.Load.Warnings.Count}")
            : string.Create(CultureInfo.InvariantCulture, $"documents={workspace.Load.DocumentCount}");

        return workspace.TakeDroppedNotice()
            ? counts + string.Create(
                CultureInfo.InvariantCulture,
                $"  idle={(int)workspace.DroppedAfter.TotalMinutes}m compilations=dropped (this call re-realizes what it needs)")
            : counts;
    }

    private static void AppendSync(ResponseBuilder response, WorkspaceSync sync, bool verbose)
    {
        if (verbose || sync.State is not WatchState.Active || sync.Gaps > 0)
            response.Note(DescribeSync(sync));
    }

    private static async Task AppendRazorAsync(
        ResponseBuilder response,
        LoadedWorkspace workspace,
        bool verbose,
        CancellationToken cancellationToken)
    {
        var razor = workspace.Indexes.Razor().FileCount;

        if (razor is 0)
            return;

        var ran = await RazorGeneratedMap.GeneratorRanAsync(workspace, cancellationToken).ConfigureAwait(false);

        if (!ran)
        {
            response.Note(string.Create(
                CultureInfo.InvariantCulture,
                $"razor={razor} files generator=unavailable - the Razor source generator produced nothing, so component types cannot be resolved; build the solution, or match its SDK to the terse version"));

            return;
        }

        if (verbose)
            response.Note(string.Create(CultureInfo.InvariantCulture, $"razor={razor} files generator=ok"));
    }

    private static string Describe(LoadedWorkspace workspace, bool relative) => string.Create(
    CultureInfo.InvariantCulture,
    $"{(relative ? PositionFormat.Relative(workspace.Root, workspace.SolutionPath) : workspace.SolutionPath)}  worktree={workspace.Git.WorktreeName} branch={workspace.Git.Branch}  projects={workspace.Load.ProjectCount}{Chosen(workspace.Load.Axes)}");

    private static string Chosen(LoadAxes axes) => string.Concat(axes.Properties().Select(static property => property.Key switch
    {
        "Configuration" => "  configuration=" + property.Value,
        _ => "  targetFramework=" + property.Value,
    }));

    private static string Render(WorkspaceRegistry registry, WorkspaceLoadResult result, bool verbose)
    {
        var loaded = Find(registry, result.SolutionPath);
        var response = new ResponseBuilder("load_workspace", result.SolutionPath).Verbose(verbose);

        if (!verbose)
            response.Note(Shown(loaded, result.SolutionPath));

        response.Note(Loaded(result, verbose));

        if (result.Eviction is { } eviction)
            response.Note(eviction.Describe(DateTimeOffset.UtcNow));

        if (result.Displaced is { } displaced)
            response.Note(displaced);

        AppendLoadDiagnostics(response, result, verbose);
        AppendRestoreState(response, result.Unrestored);

        if (loaded is { CompilationsRealized: false })
            response.Note(OfferMemo.First("load_workspace", "compilations=cold") ? "compilations=cold - the first semantic call realizes them and pays for it once" + Kept(registry.IdleFor) : "compilations=cold");

        return response.ToString();
    }

    internal static string Kept(TimeSpan idleFor) => idleFor > TimeSpan.Zero
        ? string.Create(CultureInfo.InvariantCulture, $"; kept until the server serves no call for {(int)idleFor.TotalMinutes}m, then released - --idle-minutes, TERSE_IDLE_MINUTES or {IdleLimit.Setting} raises it, 0 keeps them; memory pressure releases another workspace's sooner")
        : "; kept for the life of the server";

    private static string Loaded(WorkspaceLoadResult result, bool verbose) => verbose
        ? string.Create(
            CultureInfo.InvariantCulture,
            $"projects={result.ProjectCount} documents={result.DocumentCount} elapsedMs={result.ElapsedMilliseconds} failures={result.Failures.Count} warnings={result.Warnings.Count}{Chosen(result.Axes)}")
        : string.Create(
            CultureInfo.InvariantCulture,
            $"projects={result.ProjectCount} documents={result.DocumentCount} failures={result.Failures.Count}{Chosen(result.Axes)}");

    private static void AppendLoadDiagnostics(ResponseBuilder response, WorkspaceLoadResult result, bool verbose)
    {
        var root = Path.GetDirectoryName(result.SolutionPath) ?? string.Empty;

        AppendFailures(response, result.Failures, root, verbose);
        AppendWarnings(response, result.Warnings, root, verbose);
        AppendUnresolvedAnalyzers(response, result.Unresolved, root);

        foreach (var mismatch in result.Mismatched)
            response.Note(mismatch);
    }

    private static void AppendFailures(ResponseBuilder response, IReadOnlyList<string> failures, string root, bool verbose)
    {
        if (failures.Count is 0)
            return;

        if (!verbose)
        {
            AppendFailedProjects(response, failures, root);

            return;
        }

        foreach (var failure in failures)
            response.Line("FAILED " + LoadFailureSummary.Relative(failure, root));
    }

    private static void AppendFailedProjects(ResponseBuilder response, IReadOnlyList<string> failures, string root)
    {
        var groups = LoadFailureSummary.Group(failures);
        var shown = Math.Min(groups.Length, MaxFailureGroups);

        response.Note(string.Create(
            CultureInfo.InvariantCulture,
            $"{failures.Count} load failure(s) in {groups.Length} project(s)"));

        for (var index = 0; index < shown; index++)
        {
            response.Line(string.Create(
                CultureInfo.InvariantCulture,
                $"FAILED {LoadFailureSummary.Relative(groups[index].Project, root)}  messages={groups[index].Count}"));
        }

        if (groups.Length > shown)
            response.Note(string.Create(CultureInfo.InvariantCulture, $"{groups.Length - shown} more project(s) not listed"));
    }

    private static void AppendWarnings(ResponseBuilder response, IReadOnlyList<string> warnings, string root, bool verbose)
    {
        if (warnings.Count is 0)
            return;

        if (!verbose)
        {
            response.Note(string.Create(
                CultureInfo.InvariantCulture,
                $"{warnings.Count} MSBuild message(s) from project(s) that loaded, not load failures"));

            return;
        }

        response.Line(string.Create(
            CultureInfo.InvariantCulture,
            $"{warnings.Count} MSBuild message(s) from project(s) that loaded - advisories, not load failures:"));

        foreach (var warning in warnings)
            response.Line("MSBUILD advisory " + LoadFailureSummary.Relative(warning, root));
    }

    private static string DescribeSync(WorkspaceSync sync) => string.Create(
        CultureInfo.InvariantCulture,
        $"watch={DescribeWatch(sync)} gen={sync.Generations} pending={sync.PendingCount} lastSyncMs={sync.LastSyncMilliseconds} gaps={sync.Gaps}");

    private static string DescribeWatch(WorkspaceSync sync) => sync.State switch
    {
        WatchState.Active => "active",
        WatchState.Off => "off",
        _ => "degraded(" + (sync.StateDetail ?? "unknown") + ")",
    };

    private static string RenderProjects(LoadedWorkspace workspace, string? filter, string[] names, CancellationToken cancellationToken)
    {
        var projects = workspace.Solution.Projects
            .Where(project => Matches(project.Name, filter))
            .OrderBy(project => project.Name, StringComparer.Ordinal)
            .ToArray();
        var response = new ResponseBuilder("list_projects", workspace.SolutionPath);

        response.Summary(projects.Length, projects.Length, "projects", "filter=");

        foreach (var project in projects)
        {
            response.Line(string.Create(
                CultureInfo.InvariantCulture,
                $"{project.Name}  {project.Language}  documents={project.Documents.Count()}  {PositionFormat.Relative(workspace.Root, project.FilePath)}{Evaluated(project.FilePath, names, cancellationToken)}"));
        }

        return response.ToString();
    }

    private static bool Matches(string name, string? filter) =>
        filter is not { Length: > 0 } || name.Contains(filter, StringComparison.OrdinalIgnoreCase);

    private const int MaxFailureGroups = 20;

    private static void AppendMappedAnalyzers(ResponseBuilder response, LoadedWorkspace workspace, bool verbose)
    {
        var mapped = MappedAnalyzers.Of(workspace.Solution, workspace.Root);

        if (mapped.Length is 0 && !verbose)
            return;

        response.Note(MappedNote(mapped.Length));

        if (!verbose)
            return;

        foreach (var assembly in mapped)
            response.Line(assembly);
    }

    private static string MappedNote(int count) => count is 0
        ? "mapped=0"
        : string.Create(
            CultureInfo.InvariantCulture,
            $"mapped={count} analyzer or source-generator assembly(ies) are held by this server process (pid {Environment.ProcessId}); an external build that copies over them fails MSB3027, and only restarting the server releases them");

    private static LoadedWorkspace? Find(WorkspaceRegistry registry, string solutionPath)
    {
        foreach (var loaded in registry.All())
        {
            if (Path.GetFullPath(loaded.SolutionPath).Equals(Path.GetFullPath(solutionPath), StringComparison.OrdinalIgnoreCase))
                return loaded;
        }

        return null;
    }

    private static string Shown(LoadedWorkspace? loaded, string solutionPath) =>
        loaded is null ? solutionPath : PositionFormat.Relative(loaded.Root, solutionPath);

    private Result<string> Resolved(string target)
    {
        var full = Path.GetFullPath(target);
        var matched = new List<string>();

        foreach (var loaded in context.Registry.All())
        {
            if (Path.GetFullPath(loaded.SolutionPath).Equals(full, StringComparison.OrdinalIgnoreCase)
                || Shown(loaded, loaded.SolutionPath).Equals(target, StringComparison.OrdinalIgnoreCase))
            {
                matched.Add(loaded.SolutionPath);
            }
        }

        return matched switch
        {
            [var only] => Result.Ok(only),
            [] => ByName(target),
            _ => Result.Fail<string>(Ambiguous(target, matched.Count)),
        };
    }

    private static string Version()
    {
        var version = UpdateSettings.Version();

        return version.Length is 0 ? "terse=unknown" : "terse=" + version;
    }

    private async Task AppendSelfChecksAsync(ResponseBuilder response, LoadedWorkspace workspace, bool verbose, CancellationToken cancellationToken)
    {
        if (!verbose)
            return;

        foreach (var check in await Doctor.SelfChecksAsync(workspace, context.Registry, cancellationToken).ConfigureAwait(false))
            response.Note(check);
    }

    private static string RenderOwner(LoadedWorkspace workspace, string path)
    {
        var response = new ResponseBuilder("list_projects", path);
        var resolved = PathGuard.Resolve(workspace, path);

        if (!resolved.IsOk)
            return resolved.Error!.Render();

        if (DocumentLookup.Find(workspace, path) is { } document)
        {
            response.Summary(1, 1, "projects");
            response.Line(Owner(workspace, document.Project, "compiles it - an edit is compile-gated"));

            return response.ToString();
        }

        if (FileService.CompilingProject(workspace, resolved.Value!) is { } globbing)
        {
            response.Summary(1, 1, "projects");
            response.Line(Owner(workspace, globbing, "would compile it once written - a new file there is compile-gated"));

            return response.ToString();
        }

        response.Summary(0, 0, "projects");
        response.Note("no project of this solution compiles that path, so an edit to it is not compile-gated");

        return response.ToString();
    }

    private static string Owner(LoadedWorkspace workspace, Microsoft.CodeAnalysis.Project project, string verdict) => string.Create(
        CultureInfo.InvariantCulture,
        $"{project.Name}  {PositionFormat.Relative(workspace.Root, project.FilePath)}  {verdict}");

    private static string[] Requested(string? properties) => properties is not { Length: > 0 } names
        ? []
        : [.. names.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    private static Task<string> Listed(LoadedWorkspace loaded, string? filter, string? path, string[] names, CancellationToken cancellationToken) =>
        path is { Length: > 0 } file
            ? Task.FromResult(RenderOwner(loaded, file))
            : names.Length is 0
                ? Task.FromResult(RenderProjects(loaded, filter, names, cancellationToken))
                : Task.Run(() => RenderProjects(loaded, filter, names, cancellationToken), cancellationToken);

    private static string Evaluated(string? projectPath, string[] names, CancellationToken cancellationToken)
    {
        if (names.Length is 0 || projectPath is not { Length: > 0 } file)
            return string.Empty;

        cancellationToken.ThrowIfCancellationRequested();

        return ProjectEvaluation.Values(file, names) is { } values
            ? "  " + string.Join("  ", names.Select((name, index) => name + "=" + Shown(values[index])))
            : "  UNEVALUATED - MSBuild could not evaluate this project; restore or build it once";
    }

    private static string Shown(string value) => value is { Length: > 0 } ? value : "(unset)";

    private static string GuardAnswer(string command, string root)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root);
        var response = new ResponseBuilder("workspace_status", "guard");

        response.Line((verdict.Denied ? "guard DENIED  " : "guard ALLOWED  ") + command);

        if (verdict.Reason is { Length: > 0 } reason)
            response.Line("reason: " + reason);

        if (verdict.Routing is { Length: > 0 } routing)
            response.Line("call: " + routing);

        if (verdict.Rewrite is { Length: > 0 } rewrite)
            response.Line("rewrite: " + rewrite);

        return response.ToString();
    }

    private const int MaxGuards = 10;

    private static bool Judging(string? guard, string?[]? guards) => guard is { Length: > 0 } || guards is { Length: > 0 };

    private static string Judged(string? guard, string?[]? guards, string root, bool verbose) => guards is { Length: > 0 } batch
        ? GuardsRefusal(guard, batch) ?? GuardsAnswer(guard, batch, root, verbose)
        : GuardAnswer(guard ?? string.Empty, root);

    private static string? GuardsRefusal(string? guard, string?[] guards) =>
        (guards.Length + (guard is { Length: > 0 } ? 1 : 0), Array.FindIndex(guards, string.IsNullOrWhiteSpace)) switch
        {
            ( > MaxGuards and var total, _) => Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"guards carried {total} commands counting guard=, at most {MaxGuards} are judged in one call"),
                string.Create(CultureInfo.InvariantCulture, $"send at most {MaxGuards} per call")).Render(),
            (_, >= 0 and var blank) => Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"guards entry {blank + 1} is blank"),
                "pass each shell command as its own non-empty entry").Render(),
            _ => null,
        };

    private static string GuardsAnswer(string? guard, string?[] guards, string root, bool verbose)
    {
        var response = new ResponseBuilder("workspace_status", "guards");

        if (guard is { Length: > 0 })
            Judge(response, guard, root, verbose);

        foreach (var command in guards)
            Judge(response, command ?? string.Empty, root, verbose);

        return response.ToString();
    }

    private static void Judge(ResponseBuilder response, string command, string root, bool verbose)
    {
        var verdict = ToolGuard.Inspect("Bash", new JsonObject { ["command"] = command }, root);

        response.Line(string.Concat(
            verdict.Denied ? "DENIED  " : "ALLOWED  ",
            command,
            verdict.Routing is { Length: > 0 } ? "  call: " : null,
            verdict.Routing,
            verdict.Rewrite is { Length: > 0 } ? "  rewrite: " : null,
            verdict.Rewrite));

        if ((verbose || ToolGuard.Unjudged(verdict)) && verdict.Reason is { Length: > 0 } reason)
            response.Line("  reason: " + reason);
    }

    private static void AppendUnresolvedAnalyzers(ResponseBuilder response, UnresolvedAnalyzers analyzers, string root)
    {
        if (!analyzers.Any)
            return;

        response.Note(string.Create(
            CultureInfo.InvariantCulture,
            $"analyzers={analyzers.Paths.Count} unresolved in {analyzers.ProjectCount} project(s) - dropped so the workspace stays queryable; restore or build the analyzer packages to get their diagnostics"));

        var shown = Math.Min(analyzers.Paths.Count, MaxUnresolvedAnalyzers);

        for (var index = 0; index < shown; index++)
            response.Line("UNRESOLVED " + PositionFormat.Relative(root, analyzers.Paths[index]));

        if (analyzers.Paths.Count > shown)
            response.Note(string.Create(CultureInfo.InvariantCulture, $"{analyzers.Paths.Count - shown} more not listed"));
    }

    private const int MaxUnresolvedAnalyzers = 5;

    private static async Task<Result<string>> TargetAsync(string? path, CancellationToken cancellationToken) => path switch
    {
        _ when string.IsNullOrWhiteSpace(path) => await WorkspaceSetting.DefaultAsync(Directory.GetCurrentDirectory(), cancellationToken).ConfigureAwait(false) is { } found
            ? Result.Ok(found)
            : Result.Fail<string>(Errors.Invalid("no solution or project found", "pass an explicit path")),
        _ when Directory.Exists(path) => WorkspaceDiscovery.SolutionIn(path),
        _ => Result.Ok(path),
    };

    private Result<string> ByName(string target) => context.Registry.Named(target) switch
    {
        [var only] => Result.Ok(only.SolutionPath),
        [] => Result.Ok(target),
        var several => Result.Fail<string>(Ambiguous(target, several.Length)),
    };

    private static TerseError Ambiguous(string target, int count) => Errors.Invalid(
        string.Create(CultureInfo.InvariantCulture, $"'{target}' names {count} loaded workspaces"),
        "pass the absolute solution path; list_workspaces prints it in full for exactly this reason");

    private string NotLoaded() => context.Registry.All() switch
    {
        [] => "not loaded - nothing is loaded",
        var loaded => "not loaded - loaded: " + string.Join(", ", loaded.Select(workspace => workspace.SolutionPath)),
    };

    private const int MaxRestoreNames = 5;

    private static void AppendRestore(ResponseBuilder response, IReadOnlyList<string> unrestored) =>
        AppendRestoreLine(response, "missing", unrestored, "no project.assets.json, so package types and generated global usings answer CS0246/CS0103; build once, then load_workspace reload=true");

    private static string RestoreNames(IReadOnlyList<string> projects) => projects.Count > MaxRestoreNames
        ? string.Join(", ", projects.Take(MaxRestoreNames).Select(project => Path.GetFileName(project.AsSpan()).ToString())) + string.Create(CultureInfo.InvariantCulture, $" +{projects.Count - MaxRestoreNames} more")
        : string.Join(", ", projects.Select(project => Path.GetFileName(project.AsSpan()).ToString()));

    private static bool Unhinted(string? workspace, bool verbose, bool tools, string? guard, string?[]? guards) =>
        string.IsNullOrWhiteSpace(workspace) && Plain(verbose, tools) && !Judging(guard, guards);

    private static bool Plain(bool verbose, bool tools) => !(verbose || tools);

    private Task<string> EachLoadedAsync(CancellationToken cancellationToken) =>
        ToolBoundary.RunAsync(async () =>
        {
            await context.ReadyAsync().ConfigureAwait(false);

            var leases = context.Registry.LeaseAll();

            try
            {
                return await DescribedEachAsync(leases, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                foreach (var lease in leases)
                    lease.Dispose();
            }
        });

    private static async Task<string> DescribedEachAsync(WorkspaceLease[] leases, CancellationToken cancellationToken)
    {
        var response = new ResponseBuilder("workspace_status", string.Empty);

        response.Summary(leases.Length, leases.Length, "workspaces");

        foreach (var lease in leases)
            await AppendEachAsync(response, lease.Workspace, cancellationToken).ConfigureAwait(false);

        if (InstalledVersion.Notice() is { } installed)
            response.Note(installed);

        response.Note("pass workspace= for one workspace's full status");
        response.Note(Version());

        return await AssetBanner.RefreshedAsync(response.ToString(), leases[0].Workspace.Root, cancellationToken).ConfigureAwait(false);
    }

    private static async Task AppendEachAsync(ResponseBuilder response, LoadedWorkspace workspace, CancellationToken cancellationToken)
    {
        response.Line(Describe(workspace, relative: false));

        if (WorkspaceDivergence.Describe(await WorkspaceDivergence.FindAsync(workspace, cancellationToken).ConfigureAwait(false), verbose: false) is { } diverged)
            response.Line("  " + diverged);

        if (await SiblingSolutions.WarningAsync(workspace, cancellationToken).ConfigureAwait(false) is { } subset)
            response.Line("  " + subset);
    }

    private static string RoslynGapLine() => Doctor.RoslynGap() is { } gap ? "\n" + gap : string.Empty;

    private static void AppendRestored(ResponseBuilder response, IReadOnlyList<string> restored) =>
        AppendRestoreLine(response, "done since load", restored, "the workspace still answers without their packages, so its compile errors and the edit gate are stale; load_workspace reload=true picks them up");

    private static void AppendRestoreLine(ResponseBuilder response, string state, IReadOnlyList<string> projects, string consequence)
    {
        if (projects.Count is 0)
            return;

        response.Note(string.Create(CultureInfo.InvariantCulture, $"restore={state} in {projects.Count} project(s): {RestoreNames(projects)} - {consequence}"));
    }

    private static void AppendRestoreState(ResponseBuilder response, IReadOnlyList<string> unrestoredAtLoad)
    {
        AppendRestore(response, [.. unrestoredAtLoad.Where(UnrestoredProjects.IsUnrestored)]);
        AppendRestored(response, [.. unrestoredAtLoad.Where(UnrestoredProjects.AssetsPresent)]);
    }

    private string Aliased(string? name, WorkspaceLoadResult result) => name switch
    {
        null or "" => string.Empty,
        _ when context.Registry.Alias(name, result.SolutionPath) => "\nworkspace=" + name,
        _ => "\nworkspace=" + name + " NOT bound - another loaded solution holds it, or this load stored no workspace",
    };
}
