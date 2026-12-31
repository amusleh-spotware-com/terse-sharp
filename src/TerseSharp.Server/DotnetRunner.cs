using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using TerseSharp.Server.Dashboard;

namespace TerseSharp.Server;

public static partial class DotnetRunner
{

    private const int MaxFailures = 20;

    private const int MaxTestNames = 200;

    private const int MaxTimings = 50;

    private const int MaxTailLines = 15;

    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(30);

    public static async Task<BuildRun> BuildAsync(
        WorkspaceTarget workspace,
        string? project,
        BuildScope scope,
        bool verbose,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var target = project ?? workspace.SolutionPath;
        var run = await BuiltAsync(workspace, target, scope, timeout, cancellationToken).ConfigureAwait(false);
        var diagnostics = Diagnostics(run.Output);
        string[] outputs = [.. WrittenOutput().Matches(run.Output).Select(match => match.Groups["path"].Value.TrimEnd())];
        BuiltOutputs.Remember(outputs);
        var split = IsQuietBuild(run, diagnostics, verbose)
            ? await ChangedSplitAsync(workspace.Root, diagnostics.Warnings, cancellationToken).ConfigureAwait(false)
            : string.Empty;
        var rendered = Rendered(target, workspace.Root, run, diagnostics, verbose, split);

        return new BuildRun(run.TimedOut ? rendered + BuildDeadline(run, timeout) : rendered, Locked(run), IsQuietBuild(run, diagnostics, verbose: false) ? outputs : []);
    }

    internal static string BuildDeadline(ProcessRun run, TimeSpan timeout) => string.Create(
        CultureInfo.InvariantCulture,
        $"\nWARNING the build timed out after {run.ElapsedMilliseconds} ms; remedy: raise timeoutSeconds - it was {(int)timeout.TotalSeconds}, the maximum is {MaxTimeoutSeconds}");
    private static bool Locked(ProcessRun run) => !run.Stopped && IsLockedOutput(run.ExitCode, run.Output);

    private static bool IsGreen(ProcessRun run, TestRunReport report) =>
        run.ExitCode is 0 && !run.TimedOut && report.Total > 0 && report.Failures.Length is 0;

    private static string QuietTest(TestRunReport report, ProcessRun run, string target) => string.Create(
    CultureInfo.InvariantCulture,
    $"run_tests PASSED  passed={report.Passed} skipped={report.Skipped} total={report.Total} durationMs={report.DurationMs} elapsedMs={run.ElapsedMilliseconds}{Phases(run)}{Concurrency(report, run)}{Pathological(report, target)}") + PerProject(report);

    internal static bool IsLockedOutput(int exitCode, string output) =>
        exitCode is not 0 && LockedOutput().IsMatch(output);

    internal static async Task<TestRunResult> TestAsync(
        WorkspaceTarget workspace,
        TestRunRequest request,
        CancellationToken cancellationToken)
    {
        var reported = request with
        {
            Reporter = await TestReporterProbe.DetectAsync(workspace.Root, request.Target, cancellationToken).ConfigureAwait(false),
        };

        if (Refused(reported) is { } refusal)
            return new TestRunResult(refusal.Render(), TestRunReport.Empty, false);

        var expanded = Expanded(workspace, reported);

        if (StaleRefusal(workspace, expanded) is { } outdated)
            return new TestRunResult(outdated.Render(), TestRunReport.Empty, false);

        var results = Directory.CreateTempSubdirectory("terse-tests-");

        try
        {
            var prepared = await PreparedAsync(workspace, expanded, cancellationToken).ConfigureAwait(false);

            return prepared.Failure is { } failed
                ? new TestRunResult(failed.Response, Report(results, workspace.Root), failed.Locked, BuildFailed: true)
                : await RanAsync(workspace, expanded, results, prepared, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Discard(results);
        }
    }

    private static string Interrupted(string response, List<string> missing, int invocations, bool serial, bool timedOut) => missing.Count is 0
        ? response
        : string.Create(
            CultureInfo.InvariantCulture,
            $"{response}\nWARNING {Stopped(missing, invocations, serial, timedOut)}: {string.Join(", ", missing)}{(BatchRetry(missing, invocations, serial, timedOut) is { } retry ? "\n" + retry : string.Empty)}");

    internal static string Stopped(List<string> missing, int invocations, bool serial, bool timedOut)
    {
        var cause = timedOut ? "timed out" : "produced no results";

        return (invocations, serial, missing.Count == invocations) switch
        {
            (1, _, _) => timedOut ? "this run timed out and produced no results" : "this run produced no results",
            (_, true, _) => string.Create(CultureInfo.InvariantCulture, $"the batch stopped at the first project that {cause}; {missing.Count} of {invocations} project(s) produced no results"),
            (_, _, true) => string.Create(CultureInfo.InvariantCulture, $"every project of the batch {cause}; all {invocations} produced no results"),
            _ => string.Create(CultureInfo.InvariantCulture, $"{missing.Count} of {invocations} project(s) {cause}; the rest of the batch still ran"),
        };
    }

    internal static string? BatchRetry(List<string> missing, int invocations, bool serial, bool timedOut)
    {
        if ((timedOut, serial, invocations, missing.Count) is not (true, false, > 1, > 0))
            return null;

        const string Cause = "remedy: a project that times out only inside a concurrent batch is usually starved by its neighbours rather than hung - ";

        return missing is [var only]
            ? string.Create(CultureInfo.InvariantCulture, $"{Cause}re-run it alone: run_tests project=\"{only}\"")
            : string.Create(CultureInfo.InvariantCulture, $"{Cause}re-run them serially: run_tests projects=[{string.Join(", ", missing.Select(name => '"' + name + '"'))}] parallel=1");
    }

    private static Task<(ProcessRun Run, List<string> Missing)> InvokeAsync(
        WorkspaceTarget workspace,
        TestRunRequest request,
        string resultsDirectory,
        long preparedMilliseconds,
        CancellationToken cancellationToken) => request.IsSerial
        ? SequentialAsync(workspace, request, resultsDirectory, cancellationToken)
        : ConcurrentAsync(workspace, request with { NoBuild = true }, resultsDirectory, preparedMilliseconds, cancellationToken);

    internal static ProcessRun Merge(ProcessRun first, ProcessRun next) => new(
        first.ExitCode is 0 ? next.ExitCode : first.ExitCode,
        first.Output + "\n" + next.Output,
        first.ElapsedMilliseconds + next.ElapsedMilliseconds,
        first.TimedOut || next.TimedOut,
        first.StandardOutput + "\n" + next.StandardOutput,
        first.StandardError + "\n" + next.StandardError,
        first.Drained && next.Drained,
        first.Stopped || next.Stopped,
        Joined(first.Command, next.Command));

    private static void Discard(DirectoryInfo results)
    {
        try
        {
            results.Delete(recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static TestRunReport Report(DirectoryInfo results, string workspaceRoot, ImmutableArray<string> entries = default) =>
            TestResultParser.Parse(Directory.EnumerateFiles(results.FullName, "*.trx", RecursiveAndTolerant), workspaceRoot, entries);

    internal static string[] Arguments(TestRunRequest request, string resultsDirectory) => request.Target switch
    {
        var target when request.Direct && IsAssembly(target) => AssemblyArguments(request, resultsDirectory),
        _ when request.Reporter is TestReporter.VsTestLogger => VsTestArguments(request, resultsDirectory),
        _ => TestPlatformArguments.Of(request, resultsDirectory),
    };

    private static string[] VsTestArguments(TestRunRequest request, string resultsDirectory)
    {
        var arguments = new List<string>(16)
        {
            "test", request.Target, "-nodeReuse:false", "--nologo", "--logger", "trx", "--results-directory", resultsDirectory,
        };

        if (HangWindow(request.Timeout) is { } window)
        {
            arguments.AddRange([
                "--blame-hang-timeout",
                string.Create(CultureInfo.InvariantCulture, $"{(long)window.TotalMilliseconds}ms"),
                "--blame-hang-dump-type",
                "none",
            ]);
        }

        if (request.Filter is { Length: > 0 } filter)
            arguments.AddRange(["--filter", filter]);

        if (request.NoBuild)
            arguments.Add("--no-build");

        var scoped = request.Scope.Applied(arguments);

        return request.RunSettings.IsDefaultOrEmpty ? scoped : [.. scoped, "--", .. request.RunSettings];
    }

    internal static string RenderBuild(string target, string root, ProcessRun run, bool verbose, string split = "") =>
        Rendered(target, root, run, Diagnostics(run.Output), verbose, split);

    internal static string Relative(string line, string root) => root is { Length: > 0 }
        ? line.Replace(root + Path.DirectorySeparatorChar, string.Empty, StringComparison.OrdinalIgnoreCase)
        : line;

    private static void AppendLockWarning(ResponseBuilder response, ProcessRun run)
    {
        if (!Locked(run))
            return;

        response.Note("WARNING a locked output file blocked the operation; the loaded workspace holds MSBuild file locks");
        response.Note("remedy: see the NOTE below; the operation is retried automatically when one workspace is loaded");
    }

    internal static string RenderTest(ProcessRun run, TestRunReport report, TestRunRequest request, string root, bool interrupted = false)
    {
        if (report.Total is 0 && run.ExitCode is not 0)
            return RenderNoResults(request.Target, run, request.Verbose, root, request.Timeout, request.NoBuild);

        if (IsGreen(run, report) && !request.WantsDetail)
            return QuietTest(report, run, request.Target) + DrainNote(run) + EntryNote(report, request, interrupted) + ScopeNote(report, request);

        var shown = Math.Min(report.Failures.Length, MaxFailures);
        var response = new ResponseBuilder("run_tests", request.Target).Verbose(request.Verbose);

        AppendBuildFailure(response, run, root);
        response.Summary(shown, report.Failures.Length, "failures");
        response.Note(Counters(report, run, request.Target));

        if (request.Verbose)
            AppendCommand(response, run);

        AppendWarnings(response, run, report, request.Filter, request.Timeout);
        AppendFailures(response, report, shown, request.Verbose);
        AppendTimings(response, report, request);

        return response.ToString() + EntryNote(report, request, interrupted, Unbuilt(run)) + ScopeNote(report, request);
    }

    internal static string ScopeNote(TestRunReport report, TestRunRequest request)
    {
        if (request.Searched is 0)
            return string.Empty;

        string[] matched = [.. report.Projects.Where(project => project.Total > 0).Select(project => project.Project).Distinct(StringComparer.Ordinal)];

        return IsNarrower(matched.Length, request.Searched) ? "\n" + Scoping(matched, request.Searched) : string.Empty;
    }

    private static bool IsNarrower(int matched, int searched) =>
        matched is > 0 and <= TestRunRequest.MaxParallel && matched < searched;

    private static string Scoping(string[] matched, int searched) => matched is [var only]
        ? string.Create(CultureInfo.InvariantCulture, $"NOTE the filter matched tests in 1 of {searched} test projects, but the whole solution was run - pass project=\"{only}\" to build and run only that one")
        : string.Create(CultureInfo.InvariantCulture, $"NOTE the filter matched tests in {matched.Length} of {searched} test projects, but the whole solution was run - pass projects=[{string.Join(", ", matched.Select(name => "\"" + name + "\""))}] to build and run only those");

    internal static string RenderNoResults(string target, ProcessRun run, bool verbose, string root = "", TimeSpan deadline = default, bool noBuild = false)
    {
        var response = new ResponseBuilder("run_tests", target).Verbose(verbose);

        response.Note(run.TimedOut
            ? string.Create(CultureInfo.InvariantCulture, $"FAILED timed out after {run.ElapsedMilliseconds} ms, no test results were produced{TimeoutPhase(run, noBuild)}")
            : string.Create(CultureInfo.InvariantCulture, $"FAILED exitCode={run.ExitCode} elapsedMs={run.ElapsedMilliseconds}, no test results were produced"));

        AppendCommand(response, run);
        AppendLockWarning(response, run);
        AppendDrainWarning(response, run);
        AppendDeadlineRemedy(response, run, deadline);
        AppendFailureOutput(response, run, reported: 0, verbose, root);

        return response.ToString();
    }

    private static string Phases(ProcessRun run) => run.BuildMilliseconds > 0
        ? string.Create(CultureInfo.InvariantCulture, $" buildMs={run.BuildMilliseconds} testMs={run.ElapsedMilliseconds - run.BuildMilliseconds}")
        : string.Empty;

    internal static string TimeoutPhase(ProcessRun run, bool noBuild = false) => (TestPhaseStarted(run.Output), noBuild || run.BuildMilliseconds > 0) switch
    {
        (true, _) => " - tests were running when the deadline hit",
        (false, true) => " - the build had finished but the test host printed no start line before the deadline",
        _ => " - still BUILDING: no test run had started, so no test hung; a retry reuses what this run already compiled",
    };

    internal static bool TestPhaseStarted(string output)
    {
        foreach (var marker in TestPhaseMarkers)
        {
            if (output.Contains(marker, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static readonly string[] TestPhaseMarkers = ["Test run for ", "Starting test execution", "Running tests from ", "Discovering: ", "Passed!", "Failed!"];

    internal static string RenderTestNames(string target, ProcessRun run, string? contains, string root = "") =>
        RenderTestNames(target, run, TestNameList.Parse(run.Output, contains), root);

    private static string Counters(TestRunReport report, ProcessRun run, string target) => string.Create(
        CultureInfo.InvariantCulture,
        $"passed={report.Passed} failed={report.Failed} skipped={report.Skipped} total={report.Total} durationMs={report.DurationMs} exitCode={run.ExitCode} elapsedMs={run.ElapsedMilliseconds}{Phases(run)}{Concurrency(report, run)}{Slowest(report, run)}{Pathological(report, target)}") + PerProject(report);

    private static void AppendWarnings(ResponseBuilder response, ProcessRun run, TestRunReport report, string? filter, TimeSpan deadline)
    {
        AppendLockWarning(response, run);
        AppendDrainWarning(response, run);

        if (run.TimedOut)
            response.Note(string.Create(CultureInfo.InvariantCulture, $"WARNING timed out after {run.ElapsedMilliseconds} ms; the results below are partial"));

        AppendDeadlineRemedy(response, run, deadline);

        if (report.Total is 0)
            response.Note(NoMatch(filter));
    }

    private static string NoMatch(string? filter) => filter is { Length: > 0 }
        ? string.Create(CultureInfo.InvariantCulture, $"WARNING no test matched filter '{filter}'; this is not a green run")
        : "WARNING no test was discovered; this is not a green run";

    private static void AppendFailures(ResponseBuilder response, TestRunReport report, int shown, bool verbose)
    {
        var fold = verbose ? null : new RepeatedLineFold();
        var excerpt = new FailureExcerpt();

        for (var index = 0; index < shown; index++)
            AppendFailure(response, report.Failures[index], index + 1, new(fold, excerpt));
    }

    private readonly record struct FailureShape(RepeatedLineFold? Fold, FailureExcerpt Excerpt);

    private static void AppendFailure(ResponseBuilder response, TestFailure failure, int ordinal, FailureShape shape)
    {
        response.Note(string.Empty);
        response.Note(string.Create(CultureInfo.InvariantCulture, $"FAIL {failure.Name} ({failure.DurationMs} ms)"));

        var lines = shape.Excerpt.Lines(failure.Message);
        foreach (var line in shape.Fold?.Fold(lines, ordinal) ?? lines)
            response.Line("  " + line);

        if (failure.Frame is { Length: > 0 } frame)
            response.Line("  at " + frame);
    }

    private static void AppendTimings(ResponseBuilder response, TestRunReport report, TestRunRequest request)
    {
        if (request.IncludePassed)
            AppendLines(response, report.PassedTests, "PASS");

        if (request.Slowest > 0)
            AppendLines(response, [.. report.Slowest(request.Slowest)], "SLOW");
    }

    private static void AppendLines(ResponseBuilder response, IReadOnlyList<TestTiming> tests, string prefix)
    {
        if (tests.Count is 0)
            return;

        var shown = Math.Min(tests.Count, MaxTimings);

        response.Note(string.Empty);

        for (var index = 0; index < shown; index++)
            response.Line(string.Create(CultureInfo.InvariantCulture, $"{prefix} {tests[index].Name} ({tests[index].DurationMs} ms)"));

        if (shown < tests.Count)
            response.Note(string.Create(CultureInfo.InvariantCulture, $"{prefix} truncated=true, total={tests.Count}"));
    }

    private static void AppendTail(ResponseBuilder response, ProcessRun run, int errors, string root)
    {
        if (run.ExitCode is 0 || errors > 0)
            return;

        response.Note("FAILED with no error-severity diagnostic; last output lines:");

        foreach (var line in Tail(run.Output))
            response.Line(Relative(line, root));
    }

    internal static IEnumerable<string> Tail(string output) =>
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).TakeLast(MaxTailLines);

    private static async Task<ProcessRun> RunAsync(
            string[] arguments,
            string workingDirectory,
            TimeSpan timeout,
            CancellationToken cancellationToken,
            IReadOnlyList<KeyValuePair<string, string>>? environment = null)
    {
        var root = LinkedRoot.From(workingDirectory);
        var run = await ChildProcess.RunAsync("dotnet", root.Followed(arguments), root.Real, timeout, cancellationToken, environment).ConfigureAwait(false);

        return root.Restored(run);
    }

    [GeneratedRegex(DiagnosticShapes.Line, RegexOptions.Multiline)]
    private static partial Regex DiagnosticLine();

    [GeneratedRegex(@"MSB3021|MSB3027|being used by another process", RegexOptions.IgnoreCase)]
    private static partial Regex LockedOutput();

    internal static async Task<BuildRun> ListTestNamesAsync(
        WorkspaceTarget workspace,
        string target,
        string? contains,
        BuildScope scope,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var reporter = await TestReporterProbe.DetectAsync(workspace.Root, target, cancellationToken).ConfigureAwait(false);

        if (reporter is not TestReporter.VsTestLogger)
            return await ListedFromModulesAsync(workspace, target, contains, scope, timeout, cancellationToken).ConfigureAwait(false);

        var arguments = scope.Applied(["test", target, "-nodeReuse:false", "--nologo", "--list-tests"]);
        var run = await RunAsync(arguments, workspace.Root, timeout, cancellationToken).ConfigureAwait(false);

        return new BuildRun(RenderTestNames(target, Metered(run, target), contains, workspace.Root), Locked(run));
    }

    private static string QuietBuild(ProcessRun run, int warnings, string split) => string.Create(
        CultureInfo.InvariantCulture,
        $"build ok  errors=0 warnings={warnings}{split} emitted  elapsedMs={run.ElapsedMilliseconds}");

    internal static BuildDiagnostics Diagnostics(string output)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var lookup = seen.GetAlternateLookup<ReadOnlySpan<char>>();

        foreach (var match in DiagnosticLine().EnumerateMatches(output))
        {
            var line = output.AsSpan(match.Index, match.Length).Trim();

            if (lookup.Contains(line))
                continue;

            var text = new string(line);

            seen.Add(text);
            (IsError(line) ? errors : warnings).Add(text);
        }

        return new BuildDiagnostics([.. errors], [.. warnings]);
    }

    private static bool IsError(ReadOnlySpan<char> line)
    {
        var error = line.IndexOf(": error ", StringComparison.Ordinal);
        var warning = line.IndexOf(": warning ", StringComparison.Ordinal);

        return error >= 0 && (warning < 0 || error < warning);
    }

    internal static string BuildFailure(string[] errors)
    {
        var projects = FailedProjects(errors);

        return projects.Length is 0
            ? string.Create(CultureInfo.InvariantCulture, $"FAILED the build reported {errors.Length} error(s), so at least one project did not run; the counts below cover only what did")
            : string.Create(CultureInfo.InvariantCulture, $"FAILED {string.Join(", ", projects)} did not build ({errors.Length} error(s)), so its tests did not run; the counts below cover only the projects that built");
    }

    private static string[] FailedProjects(string[] errors)
    {
        var projects = new List<string>(errors.Length);

        foreach (var error in errors)
        {
            if (ProjectOf(error) is { Length: > 0 } project && !projects.Contains(project, StringComparer.Ordinal))
                projects.Add(project);
        }

        return [.. projects];
    }

    private static string ProjectOf(ReadOnlySpan<char> line)
    {
        var trimmed = line.TrimEnd();
        var open = trimmed.LastIndexOf('[');

        if (open < 0 || !trimmed.EndsWith(']'))
            return string.Empty;

        var path = trimmed[(open + 1)..^1];
        var frameworks = path.IndexOf("::", StringComparison.Ordinal);
        var project = frameworks < 0 ? path : path[..frameworks];
        var name = project[(project.LastIndexOfAny('/', '\\') + 1)..];
        var dot = name.LastIndexOf('.');

        return dot > 0 && name[dot..].EndsWith("proj", StringComparison.OrdinalIgnoreCase) ? new string(name[..dot]) : string.Empty;
    }

    private static void AppendBuildFailure(ResponseBuilder response, ProcessRun run, string root)
    {
        if (run.ExitCode is 0)
            return;

        var errors = Array.FindAll(Diagnostics(run.Output).Errors, line => Unindented(run.Output, line));

        if (errors.Length is 0)
            return;

        response.Note(BuildFailure(errors));

        foreach (var line in errors)
            response.Line(Relative(line, root));
    }

    private static string[] Shown(BuildDiagnostics diagnostics, bool verbose) =>
        verbose || diagnostics.Errors.Length is 0
            ? [.. diagnostics.Errors, .. diagnostics.Warnings]
            : diagnostics.Errors;

    private static void AppendHiddenWarnings(ResponseBuilder response, BuildDiagnostics diagnostics, int shown)
    {
        if (shown is 0 || shown >= Parsed(diagnostics))
            return;

        response.Note(string.Create(CultureInfo.InvariantCulture, $"warnings={diagnostics.Warnings.Length} hidden"));
    }
    private static void AppendFailureOutput(ResponseBuilder response, ProcessRun run, int reported, bool verbose, string root)
    {
        if (reported > 0 || run.ExitCode is 0)
            return;

        var diagnostics = Diagnostics(run.Output);
        var shown = ErrorsUnlessVerbose(diagnostics, verbose);

        AppendHiddenWarnings(response, diagnostics, shown.Length);

        foreach (var line in shown)
            response.Line(Relative(line, root));

        AppendTail(response, run, diagnostics.Errors.Length, root);
    }
    private static int Parsed(BuildDiagnostics diagnostics) => diagnostics.Errors.Length + diagnostics.Warnings.Length;

    private static string[] ErrorsUnlessVerbose(BuildDiagnostics diagnostics, bool verbose) =>
        verbose ? [.. diagnostics.Errors, .. diagnostics.Warnings] : diagnostics.Errors;

    internal static async Task<DotnetInstallation> InstalledAsync(string workingDirectory, CancellationToken cancellationToken)
    {
        var selected = await RunAsync(["--version"], workingDirectory, ProbeTimeout, cancellationToken).ConfigureAwait(false);
        var sdks = await RunAsync(["--list-sdks"], workingDirectory, ProbeTimeout, cancellationToken).ConfigureAwait(false);
        var runtimes = await RunAsync(["--list-runtimes"], workingDirectory, ProbeTimeout, cancellationToken).ConfigureAwait(false);

        return new DotnetInstallation(
            Answered(selected) ? selected.Output.Trim() : string.Empty,
            Answered(sdks) ? Leading(sdks.Output, ' ') : [],
            Answered(runtimes) ? Leading(runtimes.Output, '[') : []);
    }

    private static string[] Leading(string output, char terminator)
    {
        var values = new List<string>(16);

        foreach (var line in output.AsSpan().EnumerateLines())
        {
            var end = line.IndexOf(terminator);

            if (end > 0)
                values.Add(new string(line[..end].TrimEnd()));
        }

        return [.. values];
    }

    internal static string PerProject(TestRunReport report) => report.Projects.Length < 2
    ? string.Empty
    : "  " + string.Join("  ", report.Projects.Select(project => string.Create(
        CultureInfo.InvariantCulture,
        $"{project.Project}:{project.Total}/{project.DurationMs}ms")));

    internal const string ResultsDirectoryVariable = "TERSE_RESULTS_DIRECTORY";
    private const int MaxNoteLines = 20;

    private static async Task<string[]> NotesAsync(DirectoryInfo results, CancellationToken cancellationToken)
    {
        var notes = new List<string>(MaxNoteLines);

        foreach (var file in results.EnumerateFiles("terse-notes*.txt", RecursiveAndTolerant))
        {
            if (notes.Count >= MaxNoteLines)
                break;

            if (file.Length > MaxNoteBytes)
                continue;

            notes.AddRange(await ReadNoteAsync(file, cancellationToken).ConfigureAwait(false));
        }

        return [.. notes.Take(MaxNoteLines)];
    }

    private static async Task<IEnumerable<string>> ReadNoteAsync(FileInfo file, CancellationToken cancellationToken)
    {
        try
        {
            var lines = await File.ReadAllLinesAsync(file.FullName, cancellationToken).ConfigureAwait(false);

            return lines.Where(line => line.Length > 0);
        }
        catch (IOException)
        {
            return [];
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static string Noted(string response, string[] notes) => notes.Length is 0
        ? response
        : response + "\nrun notes:\n" + string.Join('\n', notes);

    private const long MaxNoteBytes = 64 * 1024;
    private static readonly EnumerationOptions RecursiveAndTolerant = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
    };
    private const string ProbeAssembly = "terse.dll";

    [GeneratedRegex(@"(?m)^\s*\S+ -> (?<path>.+\.(?:dll|exe))\s*$")]
    private static partial Regex WrittenOutput();

    private static string Probe(string assembly, string target) => string.Create(
        CultureInfo.InvariantCulture,
        $"probe: dotnet \"{assembly}\" call <tool> --workspace \"{target}\" --json '{{...}}'  - answers from the binary this build just wrote, not from the connected server");

    internal static string[] OutputNotes(string output, string root, string target)
    {
        var notes = new List<string>();

        foreach (Match match in WrittenOutput().Matches(output))
        {
            var path = match.Groups["path"].Value;

            notes.Add("wrote " + PositionFormat.Relative(root, path));

            if (Path.GetFileName(path.AsSpan()).Equals(ProbeAssembly, StringComparison.OrdinalIgnoreCase))
                notes.Add(Probe(path, target));
        }

        return [.. notes];
    }

    private static void AppendOutputs(ResponseBuilder response, ProcessRun run, string root, string target)
    {
        foreach (var note in OutputNotes(run.Output, root, target))
            response.Note(note);
    }

    internal static async Task<string> AuditPackagesAsync(
        string root,
        string projectPath,
        bool vulnerable,
        CancellationToken cancellationToken)
    {
        var flag = vulnerable ? "--vulnerable" : "--outdated";
        var run = await RunAsync(["list", projectPath, "package", flag, "--include-transitive"], root, TimeSpan.FromMinutes(3), cancellationToken).ConfigureAwait(false);
        var response = new ResponseBuilder("package_list", PositionFormat.Relative(root, projectPath));

        if (run.ExitCode is not 0 || !run.Drained)
            return await PackageAudit.AnsweredAsync(response, new AuditFailure(run, flag, root, projectPath, vulnerable), cancellationToken).ConfigureAwait(false);

        var lines = Audited(run.Output);

        response.Summary(lines.Length, lines.Length, vulnerable ? "vulnerable packages" : "outdated packages");

        foreach (var line in lines)
            response.Line(line);

        return response.ToString();
    }

    private static string[] Audited(string output)
    {
        var kept = new List<string>();

        foreach (var line in output.AsSpan().EnumerateLines())
        {
            var trimmed = line.Trim();

            if (trimmed.StartsWith("> ", StringComparison.Ordinal))
                kept.Add(new string(trimmed[2..]));
        }

        return [.. kept];
    }

    private static async Task<ProcessRun> BuiltAsync(
        WorkspaceTarget workspace,
        string target,
        BuildScope scope,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var restore = RestoreIsStale(workspace);
        var run = await RunAsync(BuildArguments(target, scope, restore), workspace.Root, timeout, cancellationToken).ConfigureAwait(false);

        if (FailedForMissingAssets(run))
        {
            var retried = await RunAsync(BuildArguments(target, scope, restore: true), workspace.Root, timeout, cancellationToken).ConfigureAwait(false);

            restore = true;
            run = retried with { ElapsedMilliseconds = run.ElapsedMilliseconds + retried.ElapsedMilliseconds };
        }

        if (restore && run.ExitCode is 0)
            Restored[workspace.Root] = RestoreInputStamp(workspace);

        return Metered(run, target);
    }

    private static string Slot(string resultsDirectory, int index, int invocations)
    {
        var slot = SlotPath(resultsDirectory, index, invocations);

        Directory.CreateDirectory(slot);

        return slot;
    }

    private static KeyValuePair<string, string>[] ResultsEnvironment(string resultsDirectory) =>
        [new(ResultsDirectoryVariable, resultsDirectory)];

    private static ProcessRun Batched(ProcessRun?[] runs, long buildMilliseconds, long testMilliseconds)
    {
        var merged = default(ProcessRun);

        foreach (var run in runs)
        {
            if (run is not null)
                merged = merged is null ? run : Merge(merged, run);
        }

        return merged is null
            ? new ProcessRun(0, string.Empty, 0)
            : merged with { ElapsedMilliseconds = buildMilliseconds + testMilliseconds, BuildMilliseconds = buildMilliseconds };
    }

    private static long Elapsed(ProcessRun?[] runs)
    {
        var elapsed = 0L;

        foreach (var run in runs)
        {
            if (run is not null)
                elapsed += run.ElapsedMilliseconds;
        }

        return elapsed;
    }

    internal static List<string> Unfinished(ImmutableArray<string> targets, ProcessRun?[] runs, string resultsDirectory)
    {
        var missing = new List<string>(targets.Length);

        for (var index = 0; index < runs.Length; index++)
        {
            if (runs[index] is null or { TimedOut: true } || !Finished(SlotPath(resultsDirectory, index, targets.Length)))
                missing.Add(Path.GetFileNameWithoutExtension(targets[index]));
        }

        return missing;
    }

    private static async Task<ProcessRun> SlottedAsync(
        WorkspaceTarget workspace,
        TestRunRequest request,
        string resultsDirectory,
        int index,
        CancellationToken cancellationToken)
    {
        var targets = request.Invocations;
        var slot = Slot(resultsDirectory, index, targets.Length);

        var run = await RunAsync(
            Arguments(request with { Target = targets[index] }, slot),
            workspace.Root,
            request.Timeout,
            cancellationToken,
            ResultsEnvironment(slot)).ConfigureAwait(false);

        if (Aborted(slot))
            ProcessLineage.Reap(run.Descendants);

        return Metered(run, targets[index]);
    }

    private static async Task<(ProcessRun Run, List<string> Missing)> SequentialAsync(
        WorkspaceTarget workspace,
        TestRunRequest request,
        string resultsDirectory,
        CancellationToken cancellationToken)
    {
        var targets = request.Invocations;
        var runs = new ProcessRun?[targets.Length];

        for (var index = 0; index < targets.Length; index++)
        {
            runs[index] = await SlottedAsync(workspace, request, resultsDirectory, index, cancellationToken).ConfigureAwait(false);

            if (runs[index] is { TimedOut: true } || !Finished(SlotPath(resultsDirectory, index, targets.Length)))
                break;
        }

        return (Batched(runs, 0, Elapsed(runs)), Unfinished(targets, runs, resultsDirectory));
    }

    private static async Task<(ProcessRun Run, List<string> Missing)> ConcurrentAsync(
        WorkspaceTarget workspace,
        TestRunRequest request,
        string resultsDirectory,
        long preparedMilliseconds,
        CancellationToken cancellationToken)
    {
        var targets = request.Invocations;
        var runs = new ProcessRun?[targets.Length];
        var options = new ParallelOptions { MaxDegreeOfParallelism = request.Degree, CancellationToken = cancellationToken };
        var stopwatch = Stopwatch.StartNew();

        await Parallel.ForAsync(0, targets.Length, options, async (index, token) =>
            runs[index] = await SlottedAsync(workspace, request, resultsDirectory, index, token).ConfigureAwait(false)).ConfigureAwait(false);

        return (Batched(runs, preparedMilliseconds, stopwatch.ElapsedMilliseconds), Unfinished(targets, runs, resultsDirectory));
    }

    private static async Task<PreparedBuild> PreparedAsync(
        WorkspaceTarget workspace,
        TestRunRequest request,
        CancellationToken cancellationToken)
    {
        if (request.IsSerial || request.NoBuild)
            return new PreparedBuild(0, null);

        var elapsed = 0L;
        var warnings = new List<string>();

        foreach (var target in request.Builds)
        {
            var run = await BuiltAsync(workspace, target, request.Scope, request.Timeout, cancellationToken).ConfigureAwait(false);
            var diagnostics = Diagnostics(run.Output);

            elapsed += run.ElapsedMilliseconds;
            warnings.AddRange(diagnostics.Warnings);

            if (run.ExitCode is not 0 || diagnostics.Errors.Length is not 0)
                return new PreparedBuild(elapsed, BatchBuildFailure(workspace, request, target, run));
        }

        return new PreparedBuild(elapsed, null, BuildVerdict(warnings.Count), [.. warnings]);
    }

    private static string Outcome(ProcessRun run) => run.TimedOut ? "timed out" : "failed";

    private static BuildRun BatchBuildFailure(WorkspaceTarget workspace, TestRunRequest request, string target, ProcessRun run) => new(
        string.Create(
            CultureInfo.InvariantCulture,
            $"{RenderBuild(target, workspace.Root, run, request.Verbose)}\nWARNING the batch build of {Path.GetFileNameWithoutExtension(target)} {Outcome(run)}, so no project ran; {Recovery(run)}"),
        Locked(run));

    private static string Recovery(ProcessRun run) => run.TimedOut
        ? "raise timeoutSeconds, or pass parallel=1 to build each project inside its own run"
        : "fix the errors above, or pass parallel=1 to build each project inside its own run";

    private static async Task<TestRunResult> RanAsync(
        WorkspaceTarget workspace,
        TestRunRequest request,
        DirectoryInfo results,
        PreparedBuild prepared,
        CancellationToken cancellationToken)
    {
        var (run, missing) = await InvokeAsync(workspace, request, results.FullName, prepared.ElapsedMilliseconds, cancellationToken).ConfigureAwait(false);
        var report = Report(results, workspace.Root, request.Entries);
        var notes = request.Verbose ? await NotesAsync(results, cancellationToken).ConfigureAwait(false) : [];
        var hung = await HangSequence.ActiveAsync(results, cancellationToken).ConfigureAwait(false);
        var early = HostExit.Early(run, request.Timeout, hung);
        var stopped = run.TimedOut || (hung.Length is not 0 && !early);
        var response = Noted(RenderTest(run, report, request, workspace.Root, stopped || early || missing.Count is not 0), notes) + await FullFailuresAsync(report, cancellationToken).ConfigureAwait(false) + StaleNote(workspace, request);
        var verdict = await VerdictAsync(workspace.Root, Building(request, prepared, run, report), cancellationToken).ConfigureAwait(false);
        var ended = early
            ? HostExit.Render(response, missing, hung, run)
            : Hung(Interrupted(response, missing, request.Invocations.Length, request.IsSerial, stopped), hung);

        return new TestRunResult(Verdicted(verdict, ended), report, Locked(run), report.Total is 0 && Unbuilt(run) is not null);
    }

    private static async Task<string> FullFailuresAsync(TestRunReport report, CancellationToken cancellationToken) =>
        await FailureExcerpt.SavedAsync(report.Failures, Math.Min(report.Failures.Length, MaxFailures), cancellationToken).ConfigureAwait(false) is { } path
            ? "\nfull text of every failure: " + path
            : string.Empty;

    internal static TimeSpan? HangWindow(TimeSpan timeout) =>
        timeout > HangMargin + HangMargin ? timeout - HangMargin : null;

    internal static string Hung(string response, string[] hung) => hung.Length is 0
        ? response
        : string.Create(
            CultureInfo.InvariantCulture,
            $"{response}\nWARNING the run was stopped while these test(s) were still running: {string.Join(", ", hung)}");

    private static readonly TimeSpan HangMargin = TimeSpan.FromSeconds(15);

    private static bool Produced(string slot) =>
        Directory.Exists(slot) && Directory.EnumerateFiles(slot, "*.trx", SearchOption.AllDirectories).Any();

    private static string SlotPath(string resultsDirectory, int index, int invocations) =>
        invocations is 1 ? resultsDirectory : Path.Combine(resultsDirectory, index.ToString(CultureInfo.InvariantCulture));

    internal static bool Finished(string slot) => Produced(slot) && !Aborted(slot);

    private static bool Aborted(string slot) =>
        Directory.Exists(slot) && Directory.EnumerateFiles(slot, "*Sequence*.xml", SearchOption.AllDirectories).Any();

    private static void AppendDeadlineRemedy(ResponseBuilder response, ProcessRun run, TimeSpan deadline = default)
    {
        if (!run.TimedOut && !Deadlined(run, deadline))
            return;

        var budget = deadline > TimeSpan.Zero ? (int)deadline.TotalSeconds : (int)(run.ElapsedMilliseconds / 1000);

        response.Note(budget >= MaxTimeoutSeconds
            ? string.Create(CultureInfo.InvariantCulture, $"remedy: the run reached its deadline and timeoutSeconds is already at the {MaxTimeoutSeconds} s maximum - split it with projects=[...] (each project gets its own budget) or narrow it with test= or filter=")
            : string.Create(CultureInfo.InvariantCulture, $"remedy: the run reached its deadline before it finished; raise timeoutSeconds - retry with timeoutSeconds={Math.Min(MaxTimeoutSeconds, Math.Max(60, budget * 2))}, the maximum is {MaxTimeoutSeconds} - or narrow the run with test= or filter="));
    }

    private static void AppendDrainWarning(ResponseBuilder response, ProcessRun run)
    {
        if (!run.Drained)
            response.Note(DrainWarning(run));
    }

    private static string DrainNote(ProcessRun run) => run.Drained ? string.Empty : "\n" + DrainWarning(run);

    private static string DrainWarning(ProcessRun run) => string.Create(
        CultureInfo.InvariantCulture,
        $"WARNING the process exited but its output stream stayed open, so what was captured is incomplete - captured={run.Output.Length} chars");

    private static bool Answered(ProcessRun run) => run.ExitCode is 0 && run.Drained;

    internal static string Unexamined(ProcessRun run, string flag) => run.Drained
        ? string.Create(CultureInfo.InvariantCulture, $"FAILED dotnet list package {flag} exited {run.ExitCode}; nothing was examined, so this is not a clean bill of health")
        : string.Create(CultureInfo.InvariantCulture, $"FAILED dotnet list package {flag} exited but its output stream stayed open, so the listing is incomplete; this is not a clean bill of health");

    private static void AppendStoppedWarning(ResponseBuilder response, ProcessRun run)
    {
        if (!run.Stopped)
            return;

        response.Note(string.Create(CultureInfo.InvariantCulture, $"WARNING the process tree was killed after {run.ElapsedMilliseconds} ms, so this listing is partial and is not the whole suite"));
        response.Note("remedy: raise timeoutSeconds, or list one project at a time with project=");
    }

    private static TerseError? Refused(TestRunRequest request) => request.Reporter switch
    {
        TestReporter.VsTestLogger => null,
        TestReporter.Unknown => Errors.UnsupportedRunner(
            "run_tests",
            "no project under this workspace declares a trx reporter, so the run would produce no results terse can read",
            "reference Microsoft.Testing.Extensions.TrxReport from the test project, or use xunit.v3, whose runner writes the report itself"),
        _ when !request.RunSettings.IsDefaultOrEmpty => Errors.UnsupportedRunner(
            "run_tests runSettings=",
            "those are VSTest RunSettings overrides, and forwarding them would make the test application refuse the whole session",
            "bound parallelism with the test framework's own configuration file - xunit.v3 reads xunit.runner.json - and re-run without runSettings="),
        _ when TestPlatformArguments.Untranslatable(request.Reporter, request.Filter) => Errors.UnsupportedRunner(
            "run_tests filter=",
            "xunit.v3 accepts the VSTest filter syntax only from 4.0.0, so this expression cannot be selected on every supported version",
            "pass test=\"Namespace.Class\" or test=\"Namespace.Class.Method\" instead, which is translated to the --filter-method every xunit.v3 accepts"),
        _ => null,
    };

    internal static string RenderTestNames(string target, ProcessRun run, string[] names, string root)
    {
        var shown = Math.Min(names.Length, MaxTestNames);
        var response = new ResponseBuilder("list_tests", target);

        response.Summary(shown, names.Length, "tests");

        AppendLockWarning(response, run);
        AppendDrainWarning(response, run);
        AppendStoppedWarning(response, run);

        for (var index = 0; index < shown; index++)
            response.Line(names[index]);

        AppendFailureOutput(response, run, names.Length, verbose: false, root);

        return response.ToString();
    }

    private static async Task<BuildRun> ListedFromModulesAsync(
            WorkspaceTarget workspace,
            string target,
            string? contains,
            BuildScope scope,
            TimeSpan timeout,
            CancellationToken cancellationToken)
    {
        var build = await BuiltAsync(workspace, target, scope, timeout, cancellationToken).ConfigureAwait(false);

        if (build.ExitCode is not 0 || Diagnostics(build.Output).Errors.Length is not 0)
            return new BuildRun(RenderBuild(target, workspace.Root, build, verbose: false), Locked(build));

        var projects = await TestReporterProbe.TestProjectsAsync(workspace.Root, target, cancellationToken).ConfigureAwait(false);
        var modules = await ModulesAsync(workspace, projects, scope, timeout, cancellationToken).ConfigureAwait(false);

        return modules.Length is 0
            ? new BuildRun(NoTestModule(target, projects).Render(), Locked(build))
            : await ListedFromAsync(workspace, target, contains, modules, timeout, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<BuildRun> ListedFromAsync(
        WorkspaceTarget workspace,
        string target,
        string? contains,
        string[] modules,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var merged = Metered(await ListedAsync(workspace, modules[0], timeout, cancellationToken).ConfigureAwait(false), target);
        var outputs = new List<string>(modules.Length) { merged.Output };

        for (var index = 1; index < modules.Length; index++)
        {
            var run = Metered(await ListedAsync(workspace, modules[index], timeout, cancellationToken).ConfigureAwait(false), target);

            outputs.Add(run.Output);
            merged = Merge(merged, run);
        }

        return new BuildRun(RenderTestNames(target, merged, TestNameList.Parse(outputs, contains), workspace.Root), Locked(merged));
    }

    private static Task<ProcessRun> ListedAsync(WorkspaceTarget workspace, string module, TimeSpan timeout, CancellationToken cancellationToken) =>
        RunAsync([module, "--list-tests"], workspace.Root, timeout, cancellationToken);

    private static ProcessRun Metered(ProcessRun run, string target)
    {
        ShellMeter.Add(run.Output, run.ExitCode is not 0, target);

        return run;
    }

    private static TerseError NoTestModule(string target, ImmutableArray<string> scanned) => Errors.Invalid(
        string.Create(
            CultureInfo.InvariantCulture,
            $"the build of {Path.GetFileName(target)} wrote no test module under the workspace root, so there is nothing to list; list_tests selects test projects by scanning each .csproj for a test framework, and that scan matched {scanned.Length} project(s){Scanned(scanned)}"),
        "pass project= naming a test project; a multi-targeted test project needs targetFramework= too, because its TargetPath does not resolve without one. run_tests selects by metadata reference instead, so the two can disagree on a solution whose test framework arrives through Directory.Build.props");

    private static async Task<string[]> ModulesAsync(
        WorkspaceTarget workspace,
        ImmutableArray<string> projects,
        BuildScope scope,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var modules = new List<string>(projects.Length);

        foreach (var project in projects)
        {
            var arguments = scope.AsProperties(["msbuild", project, "-getProperty:TargetPath", "-nologo"]);
            var run = await RunAsync(arguments, workspace.Root, timeout, cancellationToken).ConfigureAwait(false);
            var path = LastLine(run.StandardOutput);

            if (run.ExitCode is 0 && IsTestModule(workspace.Root, path))
                modules.Add(path);
        }

        return [.. modules.Distinct(PathBoundary.Comparer)];
    }

    private static bool IsTestModule(string root, string path) =>
        path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
        && PathBoundary.Contains(root, path)
        && File.Exists(path);

    private static string LastLine(string output)
    {
        var last = ReadOnlySpan<char>.Empty;

        foreach (var line in output.AsSpan().EnumerateLines())
        {
            if (!line.IsWhiteSpace())
                last = line.Trim();
        }

        return last.ToString();
    }

    private static void AppendCommand(ResponseBuilder response, ProcessRun run)
    {
        if (run.Command is { Length: > 0 } command)
            response.Note("command: " + command);
    }

    private static bool Deadlined(ProcessRun run, TimeSpan deadline) =>
        HangWindow(deadline) is { } window && run.ElapsedMilliseconds >= (long)window.TotalMilliseconds;

    private static string Concurrency(TestRunReport report, ProcessRun run) =>
            report.Projects.Length < 2 || run.ElapsedMilliseconds - run.BuildMilliseconds <= 0 || report.DurationMs <= 0
                ? string.Empty
                : string.Create(CultureInfo.InvariantCulture, $" concurrency={(double)report.DurationMs / (run.ElapsedMilliseconds - run.BuildMilliseconds):F1}x");

    private static string Slowest(TestRunReport report, ProcessRun run)
    {
        if (report.Projects.Length < 2 || report.PassedTests.IsDefaultOrEmpty || run.ElapsedMilliseconds <= 0 || report.DurationMs <= 0)
            return string.Empty;

        if ((double)report.DurationMs / run.ElapsedMilliseconds >= SerialConcurrency)
            return string.Empty;

        var widest = report.PassedTests.MaxBy(test => test.DurationMs);

        return string.Create(CultureInfo.InvariantCulture, $" slowestTest={widest.Name} {widest.DurationMs}ms");
    }

    private const double SerialConcurrency = 2;
    private const int MinimumExpandedProjects = 2;

    private static TestRunRequest Expanded(WorkspaceTarget workspace, TestRunRequest request) =>
        Expandable(request, workspace.TestProjects)
            ? request with { Targets = workspace.TestProjects, BuildTarget = request.Target, Direct = true }
            : request;

    internal static bool Expandable(TestRunRequest request, ImmutableArray<string> testProjects) =>
        !testProjects.IsDefaultOrEmpty
        && testProjects.Length >= MinimumExpandedProjects
        && request.Targets.IsDefaultOrEmpty
        && request.Parallel is not 1
        && request.Filter is not { Length: > 0 }
        && request.RunSettings.IsDefaultOrEmpty
        && request.Scope.IsDefault
        && request.Reporter is TestReporter.VsTestLogger
        && SolutionFile.IsSolutionFile(request.Target);

    private static string Joined(string first, string next) => (first.Length, next.Length) switch
    {
        (0, _) => next,
        (_, 0) => first,
        _ => first + " && " + next,
    };

    internal static bool IsAssembly(string target) => target.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);

    private static string[] AssemblyArguments(TestRunRequest request, string resultsDirectory) =>
    [
        request.Target,
    "-trx",
    Path.Combine(resultsDirectory, "results.trx"),
    "-noLogo",
    "-reporter",
    "quiet",
];

    internal static string[] BuildArguments(string target, BuildScope scope, bool restore)
    {
        string[] arguments = restore
                ? ["build", target, "-nodeReuse:false", "-v", "m", "--nologo"]
                : ["build", target, "-nodeReuse:false", "-v", "m", "--nologo", "--no-restore"];

        return scope.Applied(arguments);
    }

    internal static bool FailedForMissingAssets(ProcessRun run)
    {
        if (run.ExitCode is 0 || run.TimedOut || run.Stopped)
            return false;

        foreach (var marker in RestoreFailures)
        {
            if (run.Output.Contains(marker, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    internal static bool RestoreIsStale(WorkspaceTarget workspace) =>
        workspace.ProjectPaths.IsDefaultOrEmpty
        || !Restorable(workspace)
        || !Restored.TryGetValue(workspace.Root, out var stamp)
        || stamp != RestoreInputStamp(workspace);

    internal static int RestoreInputStamp(WorkspaceTarget workspace)
    {
        var stamp = default(HashCode);
        var walked = new HashSet<string>(StringComparer.FromComparison(PathBoundary.Comparison));

        foreach (var project in workspace.ProjectPaths)
        {
            stamp.Add(File.GetLastWriteTimeUtc(project));

            for (var current = Path.GetDirectoryName(project); current is { Length: > 0 }; current = Path.GetDirectoryName(current))
            {
                if (walked.Add(current))
                    Stamp(ref stamp, current);
            }
        }

        return stamp.ToHashCode();
    }

    private static readonly string[] RestoreInputs =
    [
        "Directory.Packages.props",
        "Directory.Build.props",
        "Directory.Build.targets",
        "packages.lock.json",
        "global.json",
        "nuget.config",
        "NuGet.Config",
    ];

    private static string[] RestoreFailures =>
    [
        "NETSDK1004",
        "NETSDK1064",
        "NU1100",
        "NU1101",
        "NU1102",
        "project.assets.json",
    ];

    private static void Stamp(ref HashCode stamp, string directory)
    {
        foreach (var name in RestoreInputs)
            stamp.Add(File.GetLastWriteTimeUtc(Path.Combine(directory, name)));
    }

    private static readonly ConcurrentDictionary<string, int> Restored = new(StringComparer.FromComparison(PathBoundary.Comparison));

    private static bool Restorable(WorkspaceTarget workspace)
    {
        foreach (var project in workspace.ProjectPaths)
        {
            if (!File.Exists(Path.Combine(Path.GetDirectoryName(project) ?? workspace.Root, "obj", "project.assets.json")))
                return false;
        }

        return true;
    }

    private static string Scanned(ImmutableArray<string> scanned) => scanned.Length is 0
        ? string.Empty
        : ": " + string.Join(", ", scanned.Take(5).Select(project => Path.GetFileName(project.AsSpan()).ToString()));

    private static string BuildVerdict(int warnings) => string.Create(
        CultureInfo.InvariantCulture,
        $"  build=ok errors=0 warnings={warnings}");

    internal static async Task<string> ChangedSplitAsync(string root, IReadOnlyList<string> warnings, CancellationToken cancellationToken)
    {
        if (warnings.Count is 0)
            return string.Empty;

        var tracked = GitRunner.ReadAsync(root, ["diff", "--name-only", "--relative", "HEAD"], cancellationToken);
        var untracked = GitRunner.ReadAsync(root, ["ls-files", "--others", "--exclude-standard"], cancellationToken);
        var answers = await Task.WhenAll(tracked, untracked).ConfigureAwait(false);

        return answers is [{ IsOk: true, Value: { } changed }, { IsOk: true, Value: { } added }]
            ? string.Create(CultureInfo.InvariantCulture, $" ({ChangedWarnings.Count(warnings, ChangedWarnings.Paths(root, changed, added))} in changed files)")
            : string.Empty;
    }

    private static async Task<string?> VerdictAsync(string root, (string? Verdict, string[] Warnings) building, CancellationToken cancellationToken) =>
        building.Verdict is null
            ? null
            : building.Verdict + await ChangedSplitAsync(root, building.Warnings, cancellationToken).ConfigureAwait(false);

    private static (string? Verdict, string[] Warnings) Building(TestRunRequest request, PreparedBuild prepared, ProcessRun run, TestRunReport report)
    {
        if (prepared.Verdict is { } verdict)
            return (verdict, prepared.Warnings ?? []);

        if (request.NoBuild || report.Total is 0)
            return (null, []);

        var diagnostics = Diagnostics(run.Output);

        return diagnostics.Errors.Length is 0 ? (BuildVerdict(diagnostics.Warnings.Length), diagnostics.Warnings) : (null, []);
    }

    private static string Verdicted(string? verdict, string response)
    {
        if (verdict is null)
            return response;

        var end = response.IndexOf('\n', StringComparison.Ordinal);

        return end < 0 ? response + verdict : response[..end] + verdict + response[end..];
    }

    private const long SlowMillisecondsPerTest = 5000;

    private const int SmallestRatedRun = 5;

    internal static string Pathological(TestRunReport report, string target)
    {
        var worst = Worst(report, target);
        var rate = Rate(worst);

        return rate >= SlowMillisecondsPerTest && worst.Total >= SmallestRatedRun
            ? string.Create(CultureInfo.InvariantCulture, $" slowAssembly={worst.Project} {rate}ms/test - pass slowest=10 to see which")
            : string.Empty;
    }

    private static TestProjectSummary Worst(TestRunReport report, string target) => report.Projects.IsDefaultOrEmpty
        ? new TestProjectSummary(Path.GetFileNameWithoutExtension(target), report.Passed, report.Failed, report.Skipped, report.Total, report.DurationMs)
        : Rated(report.Projects);

    private static long Rate(TestProjectSummary project) => project.Total > 0 ? project.DurationMs / project.Total : 0;

    private static TestProjectSummary Rated(System.Collections.Immutable.ImmutableArray<TestProjectSummary> projects)
    {
        var worst = default(TestProjectSummary);

        foreach (var project in projects)
        {
            if (project.Total >= SmallestRatedRun && Rate(project) > Rate(worst))
                worst = project;
        }

        return worst;
    }

    internal static string RerunSteered(string response, TestRunReport report, bool followsRed) =>
        followsRed && report.Failures.Length is not 0 ? string.Concat(response.AsSpan().TrimEnd('\n'), "\n\nnext: rerun_failed") : response;

    internal const int MaxTimeoutSeconds = 3600;

    private static bool Unindented(string output, string line) =>
        output.StartsWith(line, StringComparison.Ordinal) || output.Contains(string.Concat("\n", line), StringComparison.Ordinal);

    internal static string EntryNote(TestRunReport report, TestRunRequest request, bool interrupted = false, string? unbuilt = null)
    {
        if (interrupted || report.Total is 0 || request.Entries.IsDefaultOrEmpty || report.EntryRuns.Length != request.Entries.Length)
            return string.Empty;

        var note = new StringBuilder();

        for (var index = 0; index < report.EntryRuns.Length; index++)
        {
            if (report.EntryRuns[index] is 0)
                AppendEmptyEntry(note, index, request.Entries[index], unbuilt);
        }

        return note.ToString();
    }

    private const int MaxStaleShown = 3;

    internal static string StaleNote(WorkspaceTarget workspace, TestRunRequest request)
    {
        var stale = Stale(workspace, request);
        var note = new StringBuilder();

        foreach (var binary in stale.Take(MaxStaleShown))
            note.Append(CultureInfo.InvariantCulture, $"\nWARNING noBuild=true ran a binary older than its sources: {Aged(binary, workspace.Root)}; drop noBuild=true to rebuild");

        if (stale.Length > MaxStaleShown)
            note.Append(CultureInfo.InvariantCulture, $"\nWARNING {stale.Length - MaxStaleShown} more stale binary(ies) ran");

        return note.ToString();
    }

    private static bool Ran(StaleBinary binary, ImmutableArray<string> invocations, WorkspaceTarget workspace) =>
        invocations.Any(invocation => Names(binary, invocation) || (IsSolution(invocation, workspace) && IsTestOf(binary, workspace)));

    private static bool IsSolution(string invocation, WorkspaceTarget workspace) =>
        string.Equals(invocation, workspace.SolutionPath, StringComparison.OrdinalIgnoreCase);

    private static bool IsTestOf(StaleBinary binary, WorkspaceTarget workspace) =>
        workspace.TestProjects.IsDefaultOrEmpty || workspace.TestProjects.Any(test => Names(binary, test));

    private static bool Names(StaleBinary binary, string path) =>
        string.Equals(binary.ProjectPath, path, StringComparison.OrdinalIgnoreCase)
        || string.Equals(binary.OutputPath, path, StringComparison.OrdinalIgnoreCase);

    private static string Behind(TimeSpan behind) => behind.TotalMinutes >= 1
        ? string.Create(CultureInfo.InvariantCulture, $"{(int)behind.TotalMinutes}m")
        : string.Create(CultureInfo.InvariantCulture, $"{Math.Max(1, (int)behind.TotalSeconds)}s");

    internal static bool IsQuietBuild(ProcessRun run, BuildDiagnostics diagnostics, bool verbose) =>
        !verbose && run.ExitCode is 0 && run.Drained && diagnostics.Errors.Length is 0;

    private static string Rendered(string target, string root, ProcessRun run, BuildDiagnostics diagnostics, bool verbose, string split)
    {
        if (IsQuietBuild(run, diagnostics, verbose))
            return QuietBuild(run, diagnostics.Warnings.Length, split);

        var shown = Shown(diagnostics, verbose);
        var response = new ResponseBuilder("build", target).Verbose(verbose);

        response.Summary(shown.Length, Parsed(diagnostics), "diagnostics");
        response.Note(string.Create(CultureInfo.InvariantCulture, $"exitCode={run.ExitCode} elapsedMs={run.ElapsedMilliseconds}"));

        if (verbose || run.ExitCode is not 0 || !run.Drained)
            AppendCommand(response, run);

        if (verbose)
            AppendOutputs(response, run, root, target);

        AppendLockWarning(response, run);
        AppendDrainWarning(response, run);
        AppendHiddenWarnings(response, diagnostics, shown.Length);

        foreach (var diagnostic in shown)
            response.Line(Relative(diagnostic, root));

        AppendTail(response, run, diagnostics.Errors.Length, root);

        return response.ToString();
    }

    private static void AppendEmptyEntry(StringBuilder note, int index, string entry, string? unbuilt)
    {
        if (unbuilt is null)
            note.Append(CultureInfo.InvariantCulture, $"\nWARNING tests= entry {index + 1} '{entry}' ran 0 tests - check the name; an [Explicit] or ignored test runs only when it is selected alone: test=\"{entry}\"");
        else
            note.Append(CultureInfo.InvariantCulture, $"\nWARNING tests= entry {index + 1} '{entry}' ran 0 tests - not run if it is in {unbuilt}, which did not build; fix the build before checking the name");
    }

    private static string? Unbuilt(ProcessRun run) => run.ExitCode is 0
        ? null
        : FailedProjects(Array.FindAll(Diagnostics(run.Output).Errors, line => Unindented(run.Output, line))) switch
        {
            [] => null,
            var projects => string.Join(", ", projects),
        };
}

internal sealed record ProcessRun(
    int ExitCode,
    string Output,
    long ElapsedMilliseconds,
    bool TimedOut = false,
    string StandardOutput = "",
    string StandardError = "",
    bool Drained = true,
    bool Stopped = false,
    string Command = "",
    long BuildMilliseconds = 0,
    ImmutableArray<TrackedProcess> Descendants = default);

internal readonly record struct TestRunResult(string Response, TestRunReport Report, bool Locked, bool BuildFailed = false);

public readonly record struct BuildRun(string Response, bool Locked, string[]? Compiled = null);

internal readonly record struct BuildDiagnostics(string[] Errors, string[] Warnings);

internal readonly record struct DotnetInstallation(string Selected, string[] Sdks, string[] Runtimes);

internal readonly record struct PreparedBuild(long ElapsedMilliseconds, BuildRun? Failure, string? Verdict = null, string[]? Warnings = null);
