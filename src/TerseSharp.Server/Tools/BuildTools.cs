using System.Buffers;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Text;
using ModelContextProtocol.Server;
using TerseSharp.Server.Dashboard;

namespace TerseSharp.Server.Tools;

[McpServerToolType]
public sealed class BuildTools(ToolContext context, LastTestRun lastRun, UnchangedRun unchanged, DetachedRuns detached)
{
    private static readonly SearchValues<char> FilterSpecial = SearchValues.Create("\\()&|=!~");

    [McpServerTool(Name = "build")]
    [Description("Replaces Bash dotnet build. A successful build answers in one line - warnings are counted, never listed - and a failed build lists error-severity diagnostics only. A repeat of a build that already answered ok, with nothing written since, answers build UNCHANGED naming the previous verdict and its age, and force=true re-runs it. Raw MSBuild output is never returned. Pass verbose=true for every diagnostic of every severity; configuration, targetFramework and properties scope the build. projects=[...] builds up to 10 in turn. Replaces one call per project.")]
    public Task<string> Build(
        [Description("Project path; empty builds the solution.")] string? project = null,
        [Description("Build configuration, passed to dotnet as -c, e.g. Release. Empty uses the .terse.json build default, else the SDK default, which is Debug.")] string? configuration = null,
        [Description("Target framework, passed to dotnet as -f, e.g. net11.0. Empty builds every framework a multi-targeted project declares.")] string? targetFramework = null,
        [Description("MSBuild properties, each Name=Value, passed as -p:Name=Value. Applied after configuration and targetFramework.")] string[]? properties = null,
        [Description("Return every diagnostic, warnings included, and the full report even when the build succeeds. Default false, which answers a successful build in one line and hides warnings on a failed one. The warnings= count reports what this build emitted, so a build that recompiled nothing reports 0.")] bool verbose = false,
        [Description("Workspace or worktree name.")] string? workspace = null,
        [Description("Build even when this exact call already answered ok and nothing has been written since. Default false.")] bool force = false,
        [Description("Timeout seconds, 1-3600 (600).")] int timeoutSeconds = 600,
        [Description("Up to 10 project names or paths, built in turn; not with project=.")] string?[]? projects = null,
        CancellationToken cancellationToken = default) => Replayable(
        "build",
        BuildGreen,
        Key("build", [project, configuration, targetFramework, Joined(properties), Flag(verbose), workspace, Joined(projects)]),
        force,
        WatchedRun.From(() => context.WithTargetAsync(workspace, project, (target, stopping) =>
        {
            if (SelfBuilt(target, projects is not { Length: > 0 } && Whole(project, configuration)) is { } refused)
                return Task.FromResult(refused);

            return DefaultedAsync(target, configuration, projects is { Length: > 0 } ? projects : [project], chosen =>
            {
                var scope = Scoped(chosen, targetFramework, properties);

                return scope.IsOk
                    ? Each(target, project, projects, "build", resolved => BuildWithRecoveryAsync(
                        target, resolved, scope.Value, verbose, Seconds(timeoutSeconds), stopping))
                    : Task.FromResult(scope.Error!.Render());
            }, stopping);
        },
        cancellationToken: cancellationToken,
        spawns: "build",
        wait: Seconds(timeoutSeconds)), () => Ground(workspace, project), written => context.OutsideAsync(workspace, project, projects, written)),
        cancellationToken);

    private static async Task<string> DefaultedAsync(
        WorkspaceTarget target,
        string? configuration,
        IReadOnlyList<string?> projects,
        Func<string?, Task<string>> run,
        CancellationToken cancellationToken)
    {
        if (configuration is { Length: > 0 })
            return await run(configuration).ConfigureAwait(false);

        var chosen = (await BuildDefaults.LoadAsync(target.Root, cancellationToken).ConfigureAwait(false)).For(projects);
        var answer = await run(chosen).ConfigureAwait(false);

        return chosen is null ? answer : Configured(answer, chosen);
    }

    internal static string Configured(string answer, string configuration)
    {
        var marker = "  configuration=" + configuration + " (.terse.json)";
        var end = answer.IndexOf('\n', StringComparison.Ordinal);

        return end < 0 ? answer + marker : string.Concat(answer.AsSpan(0, end), marker, answer.AsSpan(end));
    }

    [McpServerTool(Name = "clean", Destructive = true)]
    [Description("Replaces Bash dotnet clean. Deletes the bin and obj directories of the workspace or of one project and reports how many files and bytes were freed, never raw MSBuild output. Unlike dotnet clean it also removes obj, and when the loaded workspace's own MSBuild file locks block the delete it unloads, retries and reloads. path= cleans a solution or project that is NOT loaded - a fixture, a sibling repository - so reproducing a cold build needs no load and no shell. A clean with nothing locked reports counters only; verbose=true adds the per-directory list. Not covered by undo_last_change.")]
    public Task<string> Clean(
    [Description("Project path; empty cleans every project under the workspace root.")] string? project = null,
    [Description("Also delete obj, the intermediate output. Default true; false leaves obj as dotnet clean does.")] bool includeIntermediate = true,
    [Description("List what would be deleted and delete nothing.")] bool dryRun = false,
    [Description("List every directory, not just the counters.")] bool verbose = false,
    [Description("Path to a .slnx, .sln, .slnf or project file that is not loaded. Its own directory is the root that is swept, so no workspace is loaded and nothing else is touched.")] string? path = null,
    [Description("Workspace or worktree name.")] string? workspace = null,
    CancellationToken cancellationToken = default)
    {
        var rejection = context.RejectWrite();

        if (rejection is not null)
            return Task.FromResult(rejection);

        return path is { Length: > 0 } unloaded
            ? Task.FromResult(CleanUnloaded(unloaded, includeIntermediate, dryRun, verbose, cancellationToken))
            : context.WithTargetAsync(
                workspace,
                project,
                (target, stopping) => SelfBuilt(target, !dryRun && project is not { Length: > 0 }) is { } refused
                    ? Task.FromResult(refused)
                    : CleanWithRecoveryAsync(target, project, includeIntermediate, dryRun, verbose, stopping),
                cancellationToken: cancellationToken,
                spawns: "clean");
    }

    [McpServerTool(Name = "run_tests")]
    [Description("Replaces Bash dotnet test. A green run answers in one line; a failure returns its message, expected and actual values and one source frame, a failed build its error diagnostics. A GREEN repeat with nothing written since answers UNCHANGED; force=true reruns. projects=[...] and tests=[...] batch a run. Replaces one call per project: built once, one merged verdict. changed=true runs what your change reaches. detach=true answers an id nothing notifies; status=<id> waitSeconds=N waits.")]
    public Task<string> RunTests(
        [Description("A fully-qualified test name, or a class or namespace prefix. Not with filter.")] string? test = null,
        [Description("VSTest filter expression; not with test. Microsoft.Testing.Platform takes FullyQualifiedName only; anything else is refused naming test=.")] string? filter = null,
        [Description("Project path; empty runs every test project.")] string? project = null,
        [Description("Up to 10 test projects, each a name or .csproj path, run concurrently under parallel; not with project=.")] string?[]? projects = null,
        [Description("Run only the test projects that reference a project changed since the load; falls back to the whole solution, naming why. Ignored with project=.")] bool changed = false,
        [Description("How many projects of a batch run at once, 0-10. 0 is one per core, 1 is serial and stops at the first timeout.")] int parallel = 0,
        [Description("VSTest RunSettings overrides, each Name=Value, e.g. [\"xUnit.MaxParallelThreads=1\"] Refused under Microsoft.Testing.Platform.")] string[]? runSettings = null,
        [Description("Build configuration, passed to dotnet as -c, e.g. Release. Empty uses the .terse.json build default, else the SDK default, which is Debug.")] string? configuration = null,
        [Description("Target framework, passed to dotnet as -f, e.g. net11.0. Empty runs every framework a multi-targeted test project declares.")] string? targetFramework = null,
        [Description("MSBuild properties, each Name=Value, passed as -p:Name=Value. Applied after configuration and targetFramework.")] string[]? properties = null,
        [Description("Run existing binaries; skip every build. One older than its sources is refused; force=true runs it.")] bool noBuild = false,
        [Description("List passing tests too.")] bool includePassed = false,
        [Description("List the N slowest tests.")] int slowest = 0,
        [Description("Return the full report even when every test passed, and the warnings of a build that failed under the run.")] bool verbose = false,
        [Description("Timeout seconds, 1-3600 (600). With projects= or a solution it is the budget for EACH project and its build; above 30s also a per-test ceiling 15s below it.")] int timeoutSeconds = 600,
        [Description("Workspace or worktree name.")] string? workspace = null,
        [Description("Up to 10 tests, classes or namespace prefixes, combined into one filter; not with filter.")] string?[]? tests = null,
        [Description("Run even when this exact call already answered green and nothing has been written since.")] bool force = false,
        [Description("Run in the background and answer an id at once; it still holds the solution.")] bool detach = false,
        [Description("Id detach=true answered: RUNNING with its age, or the verdict. \"cancel\" stops the build or test run in flight on this solution.")] string? status = null,
        [Description("With status=: wait up to N seconds, max 3600; 0 answers at once.")] int waitSeconds = 0,
        CancellationToken cancellationToken = default)
    {
        return status switch
        {
            "cancel" => CancelledAsync(workspace, project, cancellationToken),
            { Length: > 0 } => detached.StatusAsync(status, Waited(waitSeconds), cancellationToken),
            _ when waitSeconds != 0 => Task.FromResult(StatuslessWait()),
            _ => detach ? Task.FromResult(detached.Start(Run)) : Run(cancellationToken),
        };

        Task<string> Run(CancellationToken token) => Replayable(
            "run_tests",
            GreenVerdict,
            Key(
                "run_tests",
                [test, Joined(tests), filter, project, Joined(projects), Flag(changed), Count(parallel), Joined(runSettings), configuration, targetFramework, Joined(properties), Flag(noBuild), Flag(includePassed), Count(slowest), Flag(verbose), Count(timeoutSeconds), workspace]),
            force,
            WatchedRun.From(() => context.WithTargetAsync(
                workspace,
                project,
                (target, stopping) =>
                {
                    if (SelfBuilt(target, !noBuild && projects is not { Length: > 0 } && Whole(project, configuration)) is { } refused)
                        return Task.FromResult(refused);

                    var selection = Selection(test, tests, filter);

                    if (!selection.IsOk)
                        return Task.FromResult(selection.Error!.Render());

                    var degree = Parallelism(parallel);

                    if (!degree.IsOk)
                        return Task.FromResult(degree.Error!.Render());

                    var settings = Overrides(runSettings);

                    if (!settings.IsOk)
                        return Task.FromResult(settings.Error!.Render());

                    return DefaultedAsync(target, configuration, projects is { Length: > 0 } ? projects : [project], chosen =>
                    {
                        var scope = Scoped(chosen, targetFramework, properties);

                        return scope.IsOk
                            ? TestedAsync(
                                target,
                                project,
                                projects,
                                new TestRunRequest(
                                    target.SolutionPath,
                                    selection.Value,
                                    noBuild,
                                    includePassed,
                                    slowest,
                                    Seconds(timeoutSeconds),
                                    verbose,
                                    scope.Value,
                                    Parallel: degree.Value,
                                    RunSettings: settings.Value,
                                    Entries: Entries(test, tests),
                                    AllowStale: force),
                                changed,
                                stopping)
                            : Task.FromResult(scope.Error!.Render());
                    }, stopping);
                },
                changed && WholeSolution(project, projects),
                WholeSolution(project, projects),
                "run_tests",
                noBuild,
                Seconds(timeoutSeconds),
                token), () => Ground(workspace, project), written => context.OutsideAsync(workspace, project, projects, written)),
            token);
    }

    [McpServerTool(Name = "rerun_failed")]
    [Description("Replaces re-running Bash dotnet test --filter by hand. Re-runs only the remembered failures - every test a run_tests call failed that no later run has passed, so a narrower green run_tests test= never erases them - in the same workspace and target, and by default under the same configuration, targetFramework and properties that run used. tests=[...] and exclude=[...] filter that remembered list instead of replaying it whole, which is how a red round whose expectations the same edit already re-pointed is re-verified selectively; a filtered re-run always ends by naming how many remembered failures it did NOT run. It always runs: it is never answered from the unchanged-run memo, because no argument of the call names the failure list it replays. A green re-run answers in one line, and a build that failed under the re-run returns its error-severity diagnostics only, never its warnings.")]
    public Task<string> RerunFailed(
        [Description("Run existing binaries; skip the build.")] bool noBuild = false,
        [Description("Build configuration, passed to dotnet as -c. Empty reuses the configuration of the run that produced the failures.")] string? configuration = null,
        [Description("Target framework, passed to dotnet as -f. Empty reuses the target framework of the run that produced the failures.")] string? targetFramework = null,
        [Description("MSBuild properties, each written Name=Value and passed to dotnet as -p:Name=Value. Empty reuses the properties of the run that produced the failures.")] string[]? properties = null,
        [Description("Return the full report even when every re-run test passed, and the warnings of a build that failed under the re-run.")] bool verbose = false,
        [Description("Timeout seconds, 1-3600 (600).")] int timeoutSeconds = 600,
        [Description("Workspace or worktree name.")] string? workspace = null,
        [Description("Keep only the remembered failures whose name contains one of these entries, case-insensitively, at most 10. Empty replays them all.")] string?[]? tests = null,
        [Description("Drop the remembered failures whose name contains one of these entries, case-insensitively, at most 10. Applied after tests=.")] string?[]? exclude = null,
        CancellationToken cancellationToken = default) =>
        context.WithTargetAsync(workspace, null, (target, stopping) =>
        {
            if (SelfBuilt(target, !noBuild && configuration is not { Length: > 0 }) is { } refused)
                return Task.FromResult(refused);

            var memory = lastRun.Recall(target.SolutionPath);

            if (memory.Replayable(target.Root))
            {
                var replayScope = Scoped(configuration, targetFramework, properties);

                return UnbuiltReplay.Refused(tests, exclude, noBuild) is { } refusal
                    ? Task.FromResult(refusal)
                    : replayScope.IsOk
                        ? Noted(RunAsync(target, UnbuiltReplay.Request(memory, Seconds(timeoutSeconds), verbose, replayScope.Value), stopping), UnbuiltReplay.Note)
                        : Task.FromResult(replayScope.Error!.Render());
            }

            if (!memory.Covers(target.Root))
            {
                return Task.FromResult(Errors.Invalid(
                    Unremembered(lastRun.Elsewhere(target.SolutionPath)),
                    "call run_tests in this workspace first; a remembered failure is forgotten only once a later run passes it").Render());
            }

            var chosen = Chosen(memory.FailedTests, tests, exclude);

            if (!chosen.IsOk)
                return Task.FromResult(chosen.Error!.Render());

            var scope = Scoped(configuration, targetFramework, properties);

            return scope.IsOk
                ? Noted(
                    RunAsync(
                        target,
                        new TestRunRequest(
                            memory.Target,
                            Rerun(chosen.Value),
                            noBuild,
                            false,
                            0,
                            Seconds(timeoutSeconds),
                            verbose,
                            Remembered(memory.Scope, scope.Value),
                            AllowStale: true),
                        stopping),
                    Partial(chosen.Value.Length, memory.FailedTests.Length))
                : Task.FromResult(scope.Error!.Render());
        },
        cancellationToken: cancellationToken,
        spawns: "rerun_failed",
        binaries: noBuild,
        wait: Seconds(timeoutSeconds));

    [McpServerTool(Name = "list_tests")]
    [Description("Replaces Bash dotnet test --list-tests. Lists the test names a project or solution contains, without running them. A successful listing carries nothing but the names, whatever the build warned about; a build that failed under it returns its error-severity diagnostics only. configuration, targetFramework and properties scope the listing the way they scope build; projects=[...] lists up to 10. Replaces one call per project.")]
    public Task<string> ListTests(
        [Description("Substring filter on the name.")] string? contains = null,
        [Description("Project name or path; empty lists every test project.")] string? project = null,
        [Description("Build configuration, passed to dotnet as -c, e.g. Release. Empty uses the .terse.json build default, else the SDK default, which is Debug.")] string? configuration = null,
        [Description("Target framework, passed to dotnet as -f, e.g. net11.0. Empty lists every framework a multi-targeted test project declares.")] string? targetFramework = null,
        [Description("MSBuild properties, each Name=Value, passed as -p:Name=Value. Applied after configuration and targetFramework.")] string[]? properties = null,
        [Description("Timeout seconds, 1-3600 (600).")] int timeoutSeconds = 600,
        [Description("Workspace or worktree name.")] string? workspace = null,
        [Description("Up to 10 test project names or paths, listed in turn; not with project=.")] string?[]? projects = null,
        [Description("A dotnet test filter: FullyQualifiedName~X is read as contains=X, anything else is refused naming contains=. Not with contains.")] string? filter = null,
        CancellationToken cancellationToken = default)
    {
        var wanted = FilterAsContains(filter, contains);

        if (!wanted.IsOk)
            return Task.FromResult(wanted.Error!.Render());

        contains = wanted.Value;

        return context.WithTargetAsync(workspace, project, (target, stopping) =>
        {
            if (SelfBuilt(target, projects is not { Length: > 0 } && Whole(project, configuration)) is { } refused)
                return Task.FromResult(refused);

            return DefaultedAsync(target, configuration, projects is { Length: > 0 } ? projects : [project], chosen =>
            {
                var scope = Scoped(chosen, targetFramework, properties);

                return scope.IsOk
                    ? Each(target, project, projects, "list_tests", resolved => RecoveredAsync(target, "test listing", async () =>
                    {
                        var run = await DotnetRunner.ListTestNamesAsync(
                            target,
                            resolved ?? target.SolutionPath,
                            contains,
                            scope.Value,
                            Seconds(timeoutSeconds),
                            stopping).ConfigureAwait(false);

                        return new LockedRun(run.Response, run.Locked);
                    }, stopping))
                    : Task.FromResult(scope.Error!.Render());
            }, stopping);
        },
        cancellationToken: cancellationToken,
        spawns: "list_tests",
        wait: Seconds(timeoutSeconds));
    }

    private static Task<string> Each(WorkspaceTarget target, string? project, string?[]? projects, string tool, Func<string?, Task<string>> action)
    {
        if (projects is not { Length: > 0 })
            return Contained(target, project, action);

        if (project is { Length: > 0 })
        {
            return Task.FromResult(Errors.Invalid(
                "projects= was passed together with project=, and one of them would have been silently dropped",
                "pass every project in projects=, or the single one in project=").Render());
        }

        var named = PluralPaths.Combine(null, projects, "projects");

        return named.IsOk ? EachAsync(target, named.Value, tool, action) : Task.FromResult(named.Error!.Render());
    }

    private static async Task<string> EachAsync(WorkspaceTarget target, ImmutableArray<string> projects, string tool, Func<string?, Task<string>> action)
    {
        var response = new ResponseBuilder(tool, string.Empty);
        var answered = 0;

        foreach (var project in projects)
        {
            var answer = await Contained(target, project, action).ConfigureAwait(false);

            answered += answer.StartsWith("ERROR", StringComparison.Ordinal) ? 0 : 1;
            response.Line(string.Concat(project, "\n", answer));
        }

        return response.Answered(answered, projects.Length, "projects").ToString();
    }

    private async Task<string> BuildWithRecoveryAsync(
        WorkspaceTarget target,
        string? project,
        BuildScope scope,
        bool verbose,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var watch = Watched(target, scope);
        string[] compiled = [];
        var answer = await RecoveredAsync(target, "build", async () =>
        {
            var run = await DotnetRunner.BuildAsync(target, project, scope, verbose, timeout, cancellationToken).ConfigureAwait(false);
            compiled = run.Compiled ?? [];

            return new LockedRun(run.Response, run.Locked);
        }, cancellationToken).ConfigureAwait(false);

        if (watch is { } watched)
            GreenBuilds.Settled(target.Root, compiled, watched);

        return answer;
    }

    private BuildWatch? Watched(WorkspaceTarget target, BuildScope scope)
    {
        var resolved = context.Registry.Resolve(target.SolutionPath, null, semantic: false);

        if (!resolved.IsOk)
            return null;

        using var lease = resolved.Value!;

        return scope.MatchesTheLoadedModel ? BuildWatch.Over(lease.Workspace) : null;
    }

    private Task<string> CleanWithRecoveryAsync(
        WorkspaceTarget target,
        string? project,
        bool includeIntermediate,
        bool dryRun,
        bool verbose,
        CancellationToken cancellationToken) =>
        RecoveredAsync(target, "clean", () =>
        {
            var run = CleanService.Clean(target, project, includeIntermediate, dryRun, verbose, cancellationToken);

            return Task.FromResult(run.IsOk
                ? new LockedRun(run.Value!.Response, run.Value!.Locked)
                : new LockedRun(run.Error!.Render(), false));
        }, cancellationToken);

    private async Task<string> RecoveredAsync(
        WorkspaceTarget target,
        string operation,
        Func<Task<LockedRun>> run,
        CancellationToken cancellationToken)
    {
        var mark = ShellMeter.Mark;
        var first = await run().ConfigureAwait(false);

        if (!first.Locked)
            return first.Response;

        if (LockHolders.UnloadCannotRelease(first.Response))
            return first.Response + await ForeignHolderAsync(operation, first.Response, target.Root, cancellationToken).ConfigureAwait(false);

        if (!context.Registry.Unload(target.SolutionPath, reclaim: false))
            return first.Response;

        ShellMeter.Return(mark);

        try
        {
            return await RetriedAsync(target, operation, run, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            context.Registry.Settled(target.SolutionPath);
        }
    }

    private static string Recovered(string operation) => string.Create(
        CultureInfo.InvariantCulture,
        $"\nNOTE the workspace held MSBuild file locks; it was unloaded, the {operation} retried, and the workspace reloaded. Symbol ids are unchanged; undo_last_change history was carried over.");

    internal static async Task<string> StillLockedAsync(string operation, string output, string root = "", CancellationToken cancellationToken = default)
    {
        var named = await LockHolders.DescribeAsync(output, root, cancellationToken).ConfigureAwait(false);
        var holders = named.Length > 0 ? named : await LockHolders.ScannedAsync(root, cancellationToken).ConfigureAwait(false);

        return string.Create(
            CultureInfo.InvariantCulture,
            $"\nNOTE the workspace was unloaded and the {operation} retried, and the output is still locked. Analyzer and source-generator assemblies are normally mapped from a shadow copy under the per-user analyzer cache rather than from a project's own output, so they are the least likely holder - but a copy that could not be made falls back to mapping the file in place, so they are not ruled out either. This server is pid {Environment.ProcessId}, and an MSBuild BuildHost this or an earlier terse load spawned out of this tree's own bin/ is also in play. {Guidance(named.Length, holders.Length, root.Length > 0)}{holders}");
    }

    private static async Task<string> ForeignHolderAsync(string operation, string output, string root, CancellationToken cancellationToken)
    {
        var holders = await LockHolders.DescribeAsync(output, root, cancellationToken).ConfigureAwait(false);

        return string.Create(
            CultureInfo.InvariantCulture,
            $"\nNOTE the output is locked only by processes that are neither this terse server (pid {Environment.ProcessId}) nor an MSBuild host it could have spawned, so the workspace was NOT unloaded and the {operation} was not retried - unloading could not release those locks, and the loaded compilations stay warm for the next query. Wait for or stop the holder below, then retry.{holders}");
    }

    private const string ReloadFailed =
        "\nWARNING the workspace was unloaded to retry the operation and could not be reloaded; call load_workspace before using the semantic tools again.";

    private async Task<bool> ReloadAsync(string solutionPath, CancellationToken cancellationToken)
    {
        try
        {
            await context.Registry.LoadAsync(solutionPath, cancellationToken).ConfigureAwait(false);

            return true;
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException
            or UnauthorizedAccessException or OperationCanceledException)
        {
            return false;
        }
    }

    private Task<string> RunAsync(WorkspaceTarget workspace, TestRunRequest request, CancellationToken cancellationToken) => RecoveredAsync(workspace, "test run", async () =>
{
    var followsRed = lastRun.Recall(workspace.SolutionPath).FollowsRed(workspace.Root, request.Target, request.Scope);
    var result = await DotnetRunner.TestAsync(workspace, request, cancellationToken).ConfigureAwait(false);

    lastRun.Remember(
        workspace.Root,
        request.Target,
        result.Report.Failures.Select(failure => failure.Name),
        request.Scope,
        result.Report.PassedTests.Select(test => test.Name),
        TestRunMemory.Whole(request.Filter, request.Targets, result.Report.Total),
        solutionPath: workspace.SolutionPath,
        unbuilt: result.BuildFailed ? new UnbuiltRun(request.Filter, request.Targets) : null);

    return new LockedRun(DotnetRunner.RerunSteered(result.Response, result.Report, followsRed), result.Locked);
}, cancellationToken);

    internal static Result<string?> Selection(string? test, string?[]? tests, string? filter)
    {
        if ((Rejected(tests) ?? Entitied(filter)) is { } refusal)
            return Result.Fail<string?>(refusal);

        var requested = Names(test, tests);

        if (requested.Length > 0 && filter is { Length: > 0 })
        {
            return Result.Fail<string?>(Errors.Invalid(
                "test and filter cannot be combined",
                "pass test= for one name or tests=[...] for several, or filter= for a raw VSTest expression"));
        }

        return requested.Length is 0
            ? Result.Ok(filter)
            : Result.Ok<string?>(string.Join('|', requested.Select(One)));
    }

    private static string Rerun(ImmutableArray<string> failed) => string.Join('|', failed.Select(Exact));

    private static string Exact(string name) => "FullyQualifiedName=" + Escaped(Method(name));

    private static string Method(string name)
    {
        var arguments = name.IndexOf('(', StringComparison.Ordinal);

        return arguments < 0 ? name : name[..arguments];
    }

    private static string Escaped(string name)
    {
        if (name.AsSpan().IndexOfAny(FilterSpecial) < 0)
            return name;

        var text = new StringBuilder(name.Length + 8);

        foreach (var character in name)
            text.Append(FilterSpecial.Contains(character) ? "\\" + character : character.ToString());

        return text.ToString();
    }

    internal static TimeSpan Seconds(int timeoutSeconds) => TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 1, DotnetRunner.MaxTimeoutSeconds));

    private static TimeSpan Waited(int waitSeconds) => TimeSpan.FromSeconds(Math.Clamp(waitSeconds, 0, DotnetRunner.MaxTimeoutSeconds));

    private static string StatuslessWait() => Errors.Invalid(
        "waitSeconds= waits on a detached run, and no status= was passed",
        "pass status=\"<id>\" beside it, or drop waitSeconds= - a run that is not detached already waits for its verdict").Render();

    private static Task<string> Contained(WorkspaceTarget workspace, string? project, Func<string?, Task<string>> action)
    {
        if (string.IsNullOrWhiteSpace(project))
            return action(null);

        var resolved = workspace.ResolveProject(project);

        return resolved.IsOk ? action(resolved.Value!) : Task.FromResult(resolved.Error!.Render());
    }

    private readonly record struct LockedRun(string Response, bool Locked);

    private static bool IsProperty(ReadOnlySpan<char> property) =>
        property.IndexOf('=') > 0 && property[0] is not '-';

    private static Result<BuildScope> Scoped(string? configuration, string? targetFramework, IReadOnlyList<string>? properties)
    {
        foreach (var property in properties ?? [])
        {
            if (property is null || !IsProperty(property))
            {
                return Result.Fail<BuildScope>(Errors.Invalid(
                    "properties entry " + (property ?? "null") + " is not Name=Value",
                    "pass each MSBuild property as Name=Value, e.g. properties=[\"NativeAppHostEnabled=false\"]"));
            }
        }

        return Result.Ok(new BuildScope(configuration, targetFramework, properties));
    }

    internal static BuildScope Remembered(BuildScope remembered, BuildScope requested) => new(
        requested.Configuration is { Length: > 0 } ? requested.Configuration : remembered.Configuration,
        requested.TargetFramework is { Length: > 0 } ? requested.TargetFramework : remembered.TargetFramework,
        requested.Properties is { Count: > 0 } ? requested.Properties : remembered.Properties);

    private Task<string> SelectedAsync(
    WorkspaceTarget workspace,
    TestRunRequest request,
    bool changed,
    CancellationToken cancellationToken)
    {
        if (!changed)
            return RunAsync(workspace, request, cancellationToken);

        var tests = workspace.Tests;

        if (tests.IsFullRun)
            return Noted(RunAsync(workspace, request, cancellationToken), FullRunNote(tests));

        return Crowded(tests)
            ? Noted(RunAsync(workspace, request, cancellationToken), CrowdedNote(tests))
            : Noted(RunAsync(workspace, request with { Targets = tests.Run }, cancellationToken), SelectedNote(workspace.Root, tests));
    }

    internal static bool Crowded(TestSelection tests) => !tests.IsFullRun && tests.Run.Length > MaxBatchedProjects;

    internal static string CrowdedNote(TestSelection tests) => string.Create(
        CultureInfo.InvariantCulture,
        $"NOTE the change reaches {tests.Run.Length} test projects, more than the {MaxBatchedProjects} a selective run bounds, so every test project of the solution was run instead - the timeout applies per project");

    private static async Task<string> Noted(Task<string> run, string? note)
    {
        var text = await run.ConfigureAwait(false);

        return note is { Length: > 0 } ? text + "\n" + note : text;
    }

    private static string FullRunNote(TestSelection tests) => string.Create(
        CultureInfo.InvariantCulture,
        $"NOTE changed=true ran every test project - {tests.FullRunReason}");

    private static string SelectedNote(string root, TestSelection tests) => string.Create(
        CultureInfo.InvariantCulture,
        $"NOTE changed=true ran {Named(root, tests.Run)}; skipped {Named(root, tests.Skipped)}");

    private static string Named(string root, ImmutableArray<string> projects) => projects.IsDefaultOrEmpty
        ? "nothing"
        : string.Join(", ", projects.Select(path => PositionFormat.Relative(root, path)));

    private static string CleanUnloaded(string path, bool includeIntermediate, bool dryRun, bool verbose, CancellationToken cancellationToken)
    {
        var full = Path.GetFullPath(path);

        if (!File.Exists(full))
        {
            return Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"'{path}' does not exist"),
                "pass an existing .slnx, .sln, .slnf or project file, or drop path= to clean the loaded workspace").Render();
        }

        if (!SolutionFile.IsSolutionFile(full) && !SolutionFile.IsProjectFile(full))
        {
            return Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"'{path}' is not a solution or project file"),
                "path= takes a .slnx, .sln, .slnf, .csproj, .fsproj or .vbproj that is not loaded").Render();
        }

        var target = new WorkspaceTarget(full, Path.GetDirectoryName(full)!);
        var run = CleanService.Clean(target, null, includeIntermediate, dryRun, verbose, cancellationToken);

        return run.IsOk ? run.Value!.Response : run.Error!.Render();
    }

    private static Result<ImmutableArray<string>> ResolvedProjects(WorkspaceTarget workspace, string?[] projects)
    {
        if (projects.Length > MaxBatchedProjects)
            return Result.Fail<ImmutableArray<string>>(TooManyProjects(projects.Length));

        var resolved = ImmutableArray.CreateBuilder<string>();

        foreach (var entry in projects)
        {
            var found = Resolved(workspace, entry, resolved);

            if (!found.IsOk)
                return Result.Fail<ImmutableArray<string>>(found.Error!);

            resolved.Add(found.Value!);
        }

        return Result.Ok(resolved.DrainToImmutable());
    }

    internal const int MaxBatchedProjects = 10;

    private Task<string> TestedAsync(
        WorkspaceTarget target,
        string? project,
        string?[]? projects,
        TestRunRequest request,
        bool changed,
        CancellationToken cancellationToken)
    {
        if (projects is not { Length: > 0 } named)
        {
            return Contained(target, project, resolved => SelectedAsync(
                target,
                request with { Target = resolved ?? target.SolutionPath, Searched = Searched(target, resolved, changed, request.Filter) },
                resolved is null && changed,
                cancellationToken));
        }

        if (project is { Length: > 0 })
        {
            return Task.FromResult(Errors.Invalid(
                "projects= was passed together with project=, and one of them would have been silently dropped",
                "pass every project in projects=, or the single one in project=").Render());
        }

        var resolved = ResolvedProjects(target, named);

        return resolved.IsOk
            ? RunAsync(target, request with { Target = target.SolutionPath, Targets = resolved.Value }, cancellationToken)
            : Task.FromResult(resolved.Error!.Render());
    }

    private const int MaxParallel = TestRunRequest.MaxParallel;

    private static Result<int> Parallelism(int parallel) => parallel is < 0 or > MaxParallel
    ? Result.Fail<int>(Errors.Invalid(
        string.Create(CultureInfo.InvariantCulture, $"parallel was {parallel}, outside the accepted range 0-{MaxParallel}"),
        string.Create(CultureInfo.InvariantCulture, $"pass 0 for one process per core, 1 to run the projects one at a time, or up to {MaxParallel}")))
    : Result.Ok(parallel);

    private static TerseError TooManyProjects(int count) => Errors.Invalid(
        string.Create(CultureInfo.InvariantCulture, $"projects carried {count} entries, at most {MaxBatchedProjects} run in one call"),
        string.Create(CultureInfo.InvariantCulture, $"send at most {MaxBatchedProjects} per call - the timeout applies to each project, so a longer batch has no bound"));

    private static Result<string> Resolved(WorkspaceTarget workspace, string? entry, ImmutableArray<string>.Builder taken)
    {
        if (entry is not { Length: > 0 })
            return Result.Fail<string>(Errors.Invalid("'projects' carries a blank entry", "drop it, or name the project you meant to run"));

        var found = workspace.ResolveProject(entry);

        return found.IsOk && taken.Contains(found.Value!, StringComparer.OrdinalIgnoreCase)
            ? Result.Fail<string>(Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"projects names {Path.GetFileName(found.Value.AsSpan())} twice, as '{entry}'"),
                "drop the duplicate - two invocations of one test assembly run concurrently against the same output and fail tests that pass on their own"))
            : found;
    }

    private static Result<ImmutableArray<string>> Overrides(string[]? runSettings)
    {
        foreach (var setting in runSettings ?? [])
        {
            if (setting is null || !IsProperty(setting))
            {
                return Result.Fail<ImmutableArray<string>>(Errors.Invalid(
                    "runSettings entry " + (setting ?? "null") + " is not Name=Value",
                    "pass each RunSettings override as Name=Value, e.g. runSettings=[\"xUnit.MaxParallelThreads=1\"]"));
            }
        }

        return Result.Ok(runSettings is null ? ImmutableArray<string>.Empty : [.. runSettings]);
    }

    private static bool WholeSolution(string? project, string?[]? projects) =>
        string.IsNullOrWhiteSpace(project) && projects is not { Length: > 0 };

    private static string? SelfBuilt(WorkspaceTarget target, bool writes) => SelfBuild.Refusal(target, writes)?.Render();

    private static bool Whole(string? project, string? configuration) =>
        project is not { Length: > 0 } && configuration is not { Length: > 0 };

    private const int MaxTests = 10;

    private static TerseError? Rejected(string?[]? tests, string parameter = "tests")
    {
        if (tests is not { Length: > 0 } entries)
            return null;

        if (entries.Length > MaxTests)
        {
            return Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"{parameter} carried {entries.Length} entries"),
                string.Create(CultureInfo.InvariantCulture, $"pass at most {MaxTests} test names, or filter= for one raw VSTest expression"));
        }

        var blank = Array.FindIndex(entries, entry => entry is not { Length: > 0 });

        return blank < 0
            ? null
            : Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"{parameter}[{blank}] is blank"),
                string.Create(CultureInfo.InvariantCulture, $"remove the blank entry from {parameter}="));
    }

    private static string[] Names(string? single, string?[]? many) =>
    [
        .. single is { Length: > 0 } ? [single] : (string[])[],
    .. (many ?? []).Where(name => name is { Length: > 0 }).Select(name => name!),
];

    private static string One(string name) => name.Contains('(', StringComparison.Ordinal)
        ? Exact(name)
        : "FullyQualifiedName~" + Escaped(name);

    private static Result<ImmutableArray<string>> Chosen(ImmutableArray<string> failed, string?[]? tests, string?[]? exclude)
    {
        var refusal = Rejected(tests) ?? Rejected(exclude, "exclude");

        if (refusal is not null)
            return Result.Fail<ImmutableArray<string>>(refusal);

        var kept = Filtered(failed, Names(null, tests), Names(null, exclude));

        return kept.IsEmpty
            ? Result.Fail<ImmutableArray<string>>(NothingMatched(failed.Length))
            : Result.Ok(kept);
    }

    private static ImmutableArray<string> Filtered(ImmutableArray<string> failed, string[] kept, string[] dropped) =>
        kept.Length is 0 && dropped.Length is 0
            ? failed
            : [.. failed.Where(name => Wanted(name, kept, dropped))];

    private static bool Wanted(string name, string[] kept, string[] dropped) =>
        (kept.Length is 0 || Array.Exists(kept, entry => name.Contains(entry, StringComparison.OrdinalIgnoreCase)))
        && !Array.Exists(dropped, entry => name.Contains(entry, StringComparison.OrdinalIgnoreCase));

    private static TerseError NothingMatched(int remembered) => Errors.Invalid(
        string.Create(CultureInfo.InvariantCulture, $"no remembered failure matched tests= or survived exclude=: {remembered} remembered"),
        "widen tests=, drop exclude=, or call rerun_failed with neither to replay every remembered failure");

    private static string? Partial(int chosen, int remembered) => chosen == remembered
        ? null
        : string.Create(CultureInfo.InvariantCulture, $"NOTE partial rerun - {chosen} of {remembered} remembered failure(s) re-run; the {remembered - chosen} not named here were NOT verified");

    private const string GreenVerdict = "run_tests PASSED";

    private async Task<string> Replayable(string tool, string green, string key, bool force, WatchedRun run, CancellationToken cancellationToken)
    {
        await context.ReadyAsync().ConfigureAwait(false);

        if (!await SyncedAsync(cancellationToken).ConfigureAwait(false))
            return await run.InvokeAsync().ConfigureAwait(false);

        var stamp = Stamp(out var unavailable);
        var now = Stopwatch.GetTimestamp();

        if (stamp is null)
            return await Traced(run.InvokeAsync(), unavailable!).ConfigureAwait(false);

        if (!force && unchanged.Replay(tool, key, stamp, now) is { } previous)
            return previous;

        return await Memoized(green, key, stamp, run.InvokeAsync, Miss(force, key, stamp)).ConfigureAwait(false);
    }

    private async Task<string> Memoized(string green, string key, string stamp, Func<Task<string>> run, string miss)
    {
        var started = Stopwatch.GetTimestamp();
        var text = await run().ConfigureAwait(false);
        var refusal = UnchangedRun.MemoRefusal(green, text);

        if (refusal is null)
            unchanged.Remember(key, stamp, text, Stopwatch.GetTimestamp(), Stopwatch.GetElapsedTime(started));

        return Traced(text, miss, refusal);
    }

    private string? Stamp(out string? unavailable) => RunStamp.Taken(context.Registry, out unavailable);

    private static string Key(string tool, params ReadOnlySpan<string?> parts) => ReplayGate.Key(tool, parts);

    private static string Flag(bool value) => value ? "1" : "0";

    private static string Count(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Joined(IReadOnlyList<string?>? values) =>
        values is { Count: > 0 } ? string.Join(',', values) : string.Empty;

    private static string Guidance(int named, int holders, bool scanned) => (named, holders, scanned) switch
    {
        ( > 0, _, _) => "Resolve each holder below before stopping it.",
        (_, > 0, _) => "The build named no holding process, so the holders below were found in-server by scanning this machine for processes that map a file of this tree - HEURISTIC, so each is a candidate rather than a proven holder. Resolve each before stopping it, and do not list them again in a shell.",
        (_, _, true) => "The build named no holding process, and no process on this machine maps a file of this tree, so the holder is outside it - an editor, a file browser or an antivirus scan over this output directory.",
        _ => "The build named no holding process, and no workspace root was known here, so nothing was scanned for one.",
    };

    private const string BuildGreen = "build ok";
    private static readonly bool TraceMemo = Environment.GetEnvironmentVariable("TERSE_UNCHANGED_TRACE") is "1";

    private static async Task<string> Traced(Task<string> run, string unavailable)
    {
        var text = await run.ConfigureAwait(false);

        return TraceMemo
            ? string.Create(CultureInfo.InvariantCulture, $"{text}\nmemo: miss - stamp unavailable: {unavailable}; not remembered - the stamp was unavailable")
            : text;
    }

    private static string Traced(string text, string miss, string? refusal) =>
        TraceMemo
            ? string.Create(CultureInfo.InvariantCulture, $"{text}\nmemo: miss - {miss}; {(refusal is null ? "remembered" : "not remembered - " + refusal)}")
            : text;

    private string Miss(bool force, string key, string stamp) =>
        !TraceMemo ? string.Empty
            : force ? "force=true"
            : unchanged.MissReason(key, stamp);

    private Task<bool> SyncedAsync(CancellationToken cancellationToken) => RunStamp.SyncedAsync(context.Registry, cancellationToken);

    private RunGround? Ground(string? workspace, string? project)
    {
        if (context.Registry.Resolve(workspace, project) is not { IsOk: true, Value: { } lease })
            return null;

        using (lease)
            return RunGround.Around(lease.Workspace, context.Registry.All());
    }

    private static int Searched(WorkspaceTarget target, string? resolved, bool changed, string? filter) =>
        resolved is null && !changed && filter is { Length: > 0 } ? TestProjectCount(target) : 0;

    private static int TestProjectCount(WorkspaceTarget target) =>
        target.TestProjects.IsDefault ? 0 : target.TestProjects.Length;

    private static TerseError? Entitied(string? filter)
    {
        if (filter is not { Length: > 0 } || !filter.Contains('&', StringComparison.Ordinal))
            return null;

        var decoded = filter;

        for (var pass = 0; pass < MaxEntityPasses && System.Net.WebUtility.HtmlDecode(decoded) is var next && !next.Equals(decoded, StringComparison.Ordinal); pass++)
            decoded = next;

        return decoded.Equals(filter, StringComparison.Ordinal)
            ? null
            : Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"filter carries an HTML entity - '{filter}' would reach dotnet test escaped, so its operators would not act as operators and the run would select the wrong tests"),
                string.Create(CultureInfo.InvariantCulture, $"pass filter=\"{decoded}\" with the characters themselves, or tests=[...] for named tests"));
    }

    private const int MaxEntityPasses = 4;

    private Task<string> CancelledAsync(string? workspace, string? project, CancellationToken cancellationToken) =>
        context.WithTargetAsync(workspace, project, target => ActiveRuns.CancelAsync(target.SolutionPath, cancellationToken), cancellationToken: cancellationToken);

    internal static ImmutableArray<string> Entries(string? test, string?[]? tests) => Names(test, tests) is { Length: > 1 } names ? [.. names] : [];

    private static string Unremembered(ImmutableArray<string> elsewhere) => elsewhere.IsDefaultOrEmpty
        ? "no failing test is remembered for this workspace"
        : string.Create(CultureInfo.InvariantCulture, $"no failing test is remembered for this workspace; failures are remembered for {string.Join(", ", elsewhere)} - pass workspace= to replay them there");

    internal static Result<string?> FilterAsContains(string? filter, string? contains)
    {
        const string Prefix = "FullyQualifiedName~";

        return (filter, contains) switch
        {
            (null or "", _) => Result.Ok(contains),
            (_, { Length: > 0 }) => Result.Fail<string?>(Errors.Invalid("filter= and contains= were both passed", "pass contains=<a substring of the test name> alone")),
            ({ } text, _) when text.StartsWith(Prefix, StringComparison.Ordinal) && text.Length > Prefix.Length && text.AsSpan(Prefix.Length).IndexOfAny(FilterOperators) < 0 => Result.Ok<string?>(text[Prefix.Length..]),
            _ => Result.Fail<string?>(Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"filter='{filter}' is a dotnet test filter expression list_tests cannot evaluate"),
                "list_tests filters by name with contains=<substring>; filter=FullyQualifiedName~X is read as contains=X")),
        };
    }

    private static readonly SearchValues<char> FilterOperators = SearchValues.Create("|&=!~()");

    private async Task<string> RetriedAsync(
        WorkspaceTarget target,
        string operation,
        Func<Task<LockedRun>> run,
        CancellationToken cancellationToken)
    {
        var second = await run().ConfigureAwait(false);
        var reloaded = await ReloadAsync(target.SolutionPath, cancellationToken).ConfigureAwait(false);
        var trailer = second.Locked
            ? await StillLockedAsync(operation, second.Response, target.Root, cancellationToken).ConfigureAwait(false)
            : Recovered(operation);

        return second.Response + trailer + (reloaded ? string.Empty : ReloadFailed);
    }
}
