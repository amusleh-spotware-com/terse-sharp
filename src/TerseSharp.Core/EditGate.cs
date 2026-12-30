using System.Collections.Immutable;
using System.Diagnostics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

public static class EditGate
{
    public static async Task<Result<string>> ApplyAsync(
        LoadedWorkspace workspace,
        Solution updated,
        IReadOnlyList<DocumentId> changed,
        EditOptions options,
        CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var change = await ChangeAsync(workspace, updated, changed, cancellationToken).ConfigureAwait(false);

        if (await EncodingGate.RefusalAsync(change, cancellationToken).ConfigureAwait(false) is { } unheld)
            return Result.Fail<string>(unheld);

        var diff = await DiffAsync(change, !options.AllowErrors, cancellationToken).ConfigureAwait(false);
        var notes = await NotesAsync(workspace, change, options.Tool, cancellationToken).ConfigureAwait(false);
        var diffed = Stopwatch.GetTimestamp();

        var discard = workspace.LastDiscard;
        var report = options.AllowErrors
            ? null
            : await AnalyseAsync(change.Before, change.After, change.Changed, workspace.Root, discard, options, cancellationToken).ConfigureAwait(false);
        var analysed = Stopwatch.GetTimestamp();

        var policy = await PolicyGate.EvaluateAsync(workspace, change.After, change.Changed, options, cancellationToken).ConfigureAwait(false);
        var policed = Stopwatch.GetTimestamp();

        if (options.DryRun)
            return Result.Ok(GateTiming.Since(started, diffed, analysed, policed, report?.Timing ?? default).Previewed(Render(options, diff, "dryRun", report, workspace.Root, policy, notes), options.Tool, GateTiming.SlowAfter));

        if (Blocked(report, policy, options.Tool) is { } failure)
            return Forgotten(workspace.Root, failure);

        if (await PairedMarkup.RefusalAsync(workspace, change, options, cancellationToken).ConfigureAwait(false) is { } refused)
            return Forgotten(workspace.Root, refused);

        workspace.Sync.Landed(errorFree: report is { Unresolved.Length: 0, Pending.Length: 0 });

        foreach (var written in diff)
            EditPulse.Bump(written.Path);

        var timing = GateTiming.Since(started, diffed, analysed, policed, report?.Timing ?? default);
        var forced = await ForcedEdit.IntroducedAsync(options, change, discard, cancellationToken).ConfigureAwait(false);

        workspace.QueueWarm(Uncompiled(report, forced, change));

        return Result.Ok(timing.Including(forced.Timing).Appended(Render(options, diff, "applied", report, workspace.Root, policy, notes), GateTiming.SlowAfter) + workspace.TakeUnrestored() + forced.Note);
    }

    private static async Task<string[]> NotesAsync(LoadedWorkspace workspace, SolutionChange change, string tool, CancellationToken cancellationToken)
    {
        var invisible = await InvisiblePayload.NoteAsync(change.Before, change.After, change.Changed, change.Root, cancellationToken).ConfigureAwait(false);
        var redirected = await RedirectedSites.EditNoteAsync(workspace.Load.Axes, change, tool, cancellationToken).ConfigureAwait(false);
        var inactive = await InactiveReferences.EditNoteAsync(workspace, change, tool, cancellationToken).ConfigureAwait(false);

        return [.. new[] { invisible, inactive, redirected }.OfType<string>()];
    }

    private static ProjectId[] Uncompiled(GateReport? report, ForcedDiagnosis forced, SolutionChange change) =>
        report is { Timing.Scope.Narrowed: true } || forced.Uncompiled > 0 ? Dependents(change.After, change.Changed) : [];

    private static string Render(EditOptions options, DocumentDiff[] diffs, string state, GateReport? report, string root, PolicyVerdict policy, string[] notes)
    {
        var response = new ResponseBuilder(options.Tool, state).Verbose(options.Verbose);
        var condensed = Condensed(options, diffs, report, policy);
        var withheld = WithheldDeletion(options);

        if (!condensed)
            response.Summary(diffs.Length, diffs.Length, "files changed");

        if (diffs.Length is 0)
            response.Note("no change - the result is identical to what is already there");

        foreach (var note in notes)
            response.Note(note);

        if (options.DryRun && !options.Verbose)
            response.Note(withheld ? "dryRun - the deleted text is withheld; verbose=true shows the diff" : NewFilePreview.Note(options, diffs));

        if (report is not null)
            Announce(response, report, options.Verbose || options.DryRun, options.Tool, options.DryRun);

        Policy(response, policy, options);

        if (!options.DryRun && report is { NewErrors.Length: 0 } && GateCoverage.Once() is { } coverage)
            response.Note(coverage);

        if (condensed || withheld)
            return Compact(response, diffs, root);

        return NewFilePreview.Rendered(response, options, diffs, root);
    }
    private const int MaxNewWarnings = 5;

    private static void Announce(ResponseBuilder response, GateReport report, bool verbose, string tool, bool dryRun)
    {
        if (Describe(report, verbose) is { Length: > 0 } counters)
            response.Note(counters);

        if (report.Narrowed)
            response.Note("gate=project");

        foreach (var warning in report.NewWarnings.Take(MaxNewWarnings))
            response.Note("WARNING introduced  " + warning);

        if (report.NewWarnings.Length > MaxNewWarnings)
            response.Note(string.Create(CultureInfo.InvariantCulture, $"WARNING introduced {MaxNewWarnings} of {report.NewWarnings.Length} shown - analyze the changed files for the rest"));

        Informed(response, report, verbose);

        if (report.Unresolved.Length > 0)
            Unresolved(response, report, dryRun);

        if (report.Pending.Length > 0 && report.NewErrors.Length is 0)
            Deferred(response, report, dryRun);

        if (report.NewErrors.Length > 0)
            Rejected(response, report, tool);
    }

    private static void Unresolved(ResponseBuilder response, GateReport report, bool dryRun)
    {
        var outcome = dryRun ? "would be applied" : "was applied";

        response.Note(string.Create(
            CultureInfo.InvariantCulture,
            $"UNRESOLVED {report.Unresolved.Length} name(s) this project does not resolve; the edit {outcome}, not rolled back"));

        foreach (var unresolved in report.Unresolved)
            response.Note(unresolved);

        response.Note("remedy: add the missing reference to the project, or accept it if the name is resolved by a build the workspace has not seen");
    }

    private static void Rejected(ResponseBuilder response, GateReport report, string tool)
    {
        response.Note(string.Create(
            CultureInfo.InvariantCulture,
            $"WARNING this edit introduces {report.NewErrors.Length} new error(s) and would be rolled back"));

        foreach (var error in report.NewErrors)
            response.Note(error);

        Advice(response, report.Hints, tool);

        if (report.Restore is { } restore)
            response.Note(restore);
    }

    private static string Describe(GateReport report, bool verbose) => ErrorSites.Joined(
        verbose
            ? ResponseCompression.VerboseCounters(report.Errors, report.ErrorDelta, report.Warnings, report.WarningDelta)
            : ResponseCompression.Counters(report.Errors, report.ErrorDelta, report.Warnings, report.WarningDelta),
        ErrorSites.Recalled(report.SitesRoot, report.ErrorSites, report.Errors, report.VerboseSites));

    private static async Task<DocumentDiff[]> DiffAsync(SolutionChange change, bool priced, CancellationToken cancellationToken)
    {
        var diffs = new List<DocumentDiff>(change.Changed.Count);

        foreach (var id in change.Changed)
        {
            var diff = await DocumentDiff.CreateAsync(change, id, priced, cancellationToken).ConfigureAwait(false);

            if (diff is not null && !diffs.Exists(listed => string.Equals(listed.Path, diff.Path, StringComparison.Ordinal)))
                diffs.Add(diff);
        }

        return [.. diffs];
    }

    private static async Task<GateReport> AnalyseAsync(
                Solution before,
                Solution after,
                IReadOnlyList<DocumentId> changed,
                string root,
                CompilationDiscard discard,
                EditOptions options,
                CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var dependents = Affected(before, changed);
        var narrowed = await NarrowedAsync(before, after, changed, cancellationToken).ConfigureAwait(false);
        var projects = narrowed ?? dependents;
        var shaped = Stopwatch.GetTimestamp();
        var realization = Realization.Measured(before, projects, discard);
        var baseline = await TallyAsync(before, projects, root, cancellationToken).ConfigureAwait(false);
        var realized = Stopwatch.GetTimestamp();
        var compiledTally = await TallyAsync(after, projects, root, cancellationToken).ConfigureAwait(false);
        var current = Collect(
            compiledTally,
            await EmitGate.ErrorsAsync(before, after, changed, diagnostic => compiledTally.Errors.ContainsKey(Key(diagnostic, diagnostic.Location.GetLineSpan(), root)), cancellationToken).ConfigureAwait(false),
            root);
        var compiled = Stopwatch.GetTimestamp();
        var appeared = current.Errors.Where(entry => Appeared(baseline.Errors, entry)).Select(entry => entry.Key).ToArray();
        var arrived = Arrived(before, after, changed, root);
        var pending = await PendingAsync(before, after, changed, options.Tool, appeared, cancellationToken).ConfigureAwait(false);
        var regressions = appeared.Where(key => !Unresolvable(key, arrived, baseline.Errors) && Array.IndexOf(pending, key) < 0).Take(10).ToArray();
        var hints = new RollbackHints(
            await ImportHintAsync(after, changed, root, regressions, cancellationToken).ConfigureAwait(false),
            await CallerHintAsync(after, root, regressions, current.Lines, cancellationToken).ConfigureAwait(false),
            Collided(regressions, options.Usings),
            ImplementerHint(regressions),
            FieldHint(regressions),
            UndeclaredMembers.Hint(regressions));
        var timing = new AnalysisTiming(
            Stopwatch.GetElapsedTime(started, shaped),
            Stopwatch.GetElapsedTime(shaped, realized),
            Stopwatch.GetElapsedTime(realized, compiled),
            Stopwatch.GetElapsedTime(compiled),
            new GateScope(narrowed is not null, projects.Length, realization));

        return new GateReport(
            regressions,
            [.. appeared.Where(key => Unresolvable(key, arrived, baseline.Errors)).Take(10)],
            current.ErrorCount,
            current.ErrorCount - baseline.ErrorCount,
            current.WarningCount,
            current.WarningCount - baseline.WarningCount,
            hints,
            [.. current.Warnings.Where(entry => Appeared(baseline.Warnings, entry)).Select(entry => entry.Key).Order(StringComparer.Ordinal)],
            [.. current.Infos.Where(entry => Appeared(baseline.Infos, entry)).Select(entry => entry.Key).Order(StringComparer.Ordinal)],
            [.. pending.Take(10)],
            RestoreHint(after, changed, root, regressions),
            narrowed is not null && narrowed.Length < dependents.Length,
            ErrorSites.Describe(current.Errors, regressions.Length, GreenBuilds.Phantoms(root, before, baseline.Errors)),
            timing,
            root,
            options.Verbose);
    }

    internal static bool Unresolvable(string key, HashSet<string> arrived, Dictionary<string, int> baseline) =>
        UnresolvedName(key) && (baseline.ContainsKey(key) || InArrivedFile(key, arrived));

    private static bool InArrivedFile(string key, HashSet<string> arrived)
    {
        if (arrived.Count is 0)
            return false;

        var start = key.IndexOf(' ', StringComparison.Ordinal) + 1;
        var end = key.IndexOf(": ", StringComparison.Ordinal);

        return start > 0 && end > start && arrived.Contains(key[start..end]);
    }

    private static HashSet<string> Arrived(Solution before, Solution after, IReadOnlyList<DocumentId> changed, string root)
    {
        var arrived = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var id in changed)
        {
            if (before.GetDocument(id) is null && after.GetDocument(id) is { FilePath: { } path })
                arrived.Add(PositionFormat.Relative(root, path));
        }

        return arrived;
    }

    private static bool UnresolvedName(string key) =>
        key.StartsWith("CS0246 ", StringComparison.Ordinal) || key.StartsWith("CS0234 ", StringComparison.Ordinal);

    private static ProjectId[] Affected(Solution solution, IReadOnlyList<DocumentId> changed)
    {
        var graph = solution.GetProjectDependencyGraph();

        return [.. changed
            .Select(id => id.ProjectId)
            .SelectMany(id => graph.GetProjectsThatTransitivelyDependOnThisProject(id).Append(id))
            .Distinct()];
    }

    private static bool Appeared(Dictionary<string, int> baseline, KeyValuePair<string, int> entry) =>
        entry.Value > baseline.GetValueOrDefault(entry.Key);

    internal static async Task<Tally> TallyAsync(
        Solution solution,
        IReadOnlyList<ProjectId> projects,
        string root,
        CancellationToken cancellationToken)
    {
        var tally = new Tally(
            [with(StringComparer.Ordinal)],
            [with(StringComparer.Ordinal)],
            [with(StringComparer.Ordinal)],
            [with(StringComparer.Ordinal)],
            0,
            0,
            0);

        foreach (var projectId in projects)
        {
            var compilation = await Compile(solution, projectId, cancellationToken).ConfigureAwait(false);

            if (compilation is not null && solution.GetProject(projectId) is { } project)
                tally = Collect(tally, await SuppressedDiagnostics.CompilerAsync(project, compilation, cancellationToken).ConfigureAwait(false), root);
        }

        return tally;
    }

    private static Tally Collect(Tally tally, IEnumerable<Diagnostic> diagnostics, string root)
    {
        var errors = tally.ErrorCount;
        var warnings = tally.WarningCount;
        var infos = tally.InfoCount;

        foreach (var diagnostic in diagnostics)
        {
            errors += Counted(tally.Errors, tally.Lines, diagnostic, root, DiagnosticSeverity.Error);
            warnings += Counted(tally.Warnings, tally.Lines, diagnostic, root, DiagnosticSeverity.Warning);
            infos += Counted(tally.Infos, tally.Lines, diagnostic, root, DiagnosticSeverity.Info);
        }

        return tally with { ErrorCount = errors, WarningCount = warnings, InfoCount = infos };
    }

    private static string Key(Diagnostic diagnostic, FileLinePositionSpan span, string root) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{diagnostic.Id} {PositionFormat.Relative(root, span.Path)}: {diagnostic.GetMessage(CultureInfo.InvariantCulture)}");

    private static int Record(Dictionary<string, int> errors, Dictionary<string, List<int>> lines, Diagnostic diagnostic, string root)
    {
        var span = diagnostic.Location.GetLineSpan();
        var key = Key(diagnostic, span, root);

        errors[key] = errors.GetValueOrDefault(key) + 1;
        Note(lines, key, span.StartLinePosition.Line + 1);

        return 1;
    }

    private static Task<Compilation?> Compile(Solution solution, ProjectId projectId, CancellationToken cancellationToken)
    {
        var project = solution.GetProject(projectId);

        return project is null ? Task.FromResult<Compilation?>(null) : project.GetCompilationAsync(cancellationToken);
    }

    private sealed record GateReport(
        string[] NewErrors,
        string[] Unresolved,
        int Errors,
        int ErrorDelta,
        int Warnings,
        int WarningDelta,
        RollbackHints Hints,
        string[] NewWarnings,
        string[] NewInfos,
        string[] Pending,
        string? Restore = null,
        bool Narrowed = false,
        string? ErrorSites = null,
        AnalysisTiming Timing = default,
        string? SitesRoot = null,
        bool VerboseSites = false);

    internal readonly record struct Tally(
        Dictionary<string, int> Errors,
        Dictionary<string, int> Warnings,
        Dictionary<string, int> Infos,
        Dictionary<string, List<int>> Lines,
        int ErrorCount,
        int WarningCount,
        int InfoCount);
    private static string Compact(ResponseBuilder response, DocumentDiff[] diffs, string root)
    {
        foreach (var diff in diffs)
        {
            response.Line(string.Create(
                CultureInfo.InvariantCulture,
                $"{PositionFormat.Relative(root, diff.Path)}  changedLines={diff.ChangedLines}{diff.Schema}"));
        }

        return response.ToString();
    }

    private static bool WithheldDeletion(EditOptions options) => options is { Tool: "delete_symbol", DryRun: true, Verbose: false };

    private static bool Condensed(EditOptions options, DocumentDiff[] diffs, GateReport? report, PolicyVerdict policy) => !options.Verbose
        && !options.DryRun
        && diffs.Length is not 0
        && policy.Notice is null
        && report is not { NewErrors.Length: > 0 }
        && report is not { Unresolved.Length: > 0 }
        && report is not { Pending.Length: > 0 };

    private static async Task<string?> EndingAsync(
        LoadedWorkspace workspace,
        Solution before,
        DocumentId id,
        CancellationToken cancellationToken)
    {
        if ((before.GetDocument(id) ?? Sibling(workspace, before, id)) is not { } source)
            return null;

        var text = await source.GetTextAsync(cancellationToken).ConfigureAwait(false);

        return LineEndings.Uniform(text.ToString());
    }

    private static async Task<Solution> AdoptAsync(
        LoadedWorkspace workspace,
        Solution before,
        Solution solution,
        DocumentId id,
        CancellationToken cancellationToken)
    {
        if (solution.GetDocument(id) is not { } document)
            return solution;

        if (await EndingAsync(workspace, before, id, cancellationToken).ConfigureAwait(false) is not { } ending)
            return solution;

        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        var current = text.ToString();
        var adopted = LineEndings.Apply(current, ending);

        return string.Equals(current, adopted, StringComparison.Ordinal)
            ? solution
            : solution.WithDocumentText(id, SourceText.From(adopted, text.Encoding));
    }

    private static async Task<SolutionChange> ChangeAsync(
        LoadedWorkspace workspace,
        Solution updated,
        IReadOnlyList<DocumentId> changed,
        CancellationToken cancellationToken)
    {
        var ended = await AdoptEndingsAsync(workspace, updated, changed, cancellationToken).ConfigureAwait(false);
        var aligned = await LinkedEdits.AlignedAsync(workspace.Solution, ended, changed, cancellationToken).ConfigureAwait(false);

        return new SolutionChange(workspace.Solution, aligned.Solution, aligned.Changed, workspace.Root);
    }

    private static async Task<Solution> AdoptEndingsAsync(
        LoadedWorkspace workspace,
        Solution after,
        IReadOnlyList<DocumentId> changed,
        CancellationToken cancellationToken)
    {
        var solution = after;

        foreach (var id in changed)
            solution = await AdoptAsync(workspace, workspace.Solution, solution, id, cancellationToken).ConfigureAwait(false);

        return solution;
    }

    private static Document? Sibling(LoadedWorkspace workspace, Solution before, DocumentId id) => before
            .GetProject(id.ProjectId)?
            .Documents
            .FirstOrDefault(document => document.FilePath is { Length: > 0 } file
                && SourceFile.IsCSharp(file)
                && !GeneratedCode.IsGenerated(workspace.Root, file));

    private const int MaxImportHints = 3;

    private static bool IsMissingName(string key) =>
        key.StartsWith("CS0246 ", StringComparison.Ordinal) || key.StartsWith("CS0103 ", StringComparison.Ordinal);

    private static string? Quoted(string message)
    {
        var open = message.IndexOf('\'', StringComparison.Ordinal);
        var close = open < 0 ? -1 : message.IndexOf('\'', open + 1);

        if (close <= open + 1)
            return null;

        var name = message.AsSpan(open + 1, close - open - 1);
        var generic = name.IndexOf('<');

        return new string(generic < 0 ? name : name[..generic]);
    }

    private static async Task<string[]> NamespacesAsync(Project project, string name, CancellationToken cancellationToken)
    {
        var declarations = await SymbolFinder
            .FindDeclarationsAsync(project, name, ignoreCase: false, SymbolFilter.Type, cancellationToken)
            .ConfigureAwait(false);

        return [.. declarations
        .Where(symbol => symbol is { DeclaredAccessibility: Accessibility.Public, ContainingType: null, ContainingNamespace.IsGlobalNamespace: false })
        .Select(symbol => symbol.ContainingNamespace.ToDisplayString())
        .Distinct(StringComparer.Ordinal)];
    }

    private static async Task<string[]?> ImportHintAsync(
            Solution after,
            IReadOnlyList<DocumentId> changed,
            string root,
            string[] errors,
            CancellationToken cancellationToken)
    {
        if (errors.Length is 0)
            return null;

        var spaces = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var error in errors)
        {
            if (!IsMissingName(error) || Quoted(error) is not { Length: > 0 } name)
                return null;

            if (Erroring(after, root, error, changed) is not { } project)
                return null;

            if (await NamespacesAsync(project, name, cancellationToken).ConfigureAwait(false) is not [var only])
                return null;

            spaces.Add(only);
        }

        return spaces.Count > MaxImportHints ? null : [.. spaces];
    }

    private static Project? Edited(Solution after, IReadOnlyList<DocumentId> changed)
    {
        foreach (var id in changed)
        {
            if (after.GetDocument(id)?.Project is { } project)
                return project;
        }

        return null;
    }

    private static string? PathOf(string error)
    {
        var space = error.IndexOf(' ', StringComparison.Ordinal);
        var colon = space < 0 ? -1 : error.IndexOf(": ", space, StringComparison.Ordinal);

        return colon < 0 ? null : error[(space + 1)..colon];
    }

    private static Project? Erroring(Solution after, string root, string error, IReadOnlyList<DocumentId> changed)
    {
        if (PathOf(error) is { Length: > 0 } relative
            && after.GetDocumentIdsWithFilePath(Path.Combine(root, relative)) is [var id, ..]
            && after.GetDocument(id)?.Project is { } project)
        {
            return project;
        }

        return Edited(after, changed);
    }

    private const int MaxCallerHints = 5;

    private static bool IsCallShape(string key) =>
        key.StartsWith("CS7036 ", StringComparison.Ordinal)
        || key.StartsWith("CS1501 ", StringComparison.Ordinal)
        || key.StartsWith("CS1503 ", StringComparison.Ordinal)
        || key.StartsWith("CS1729 ", StringComparison.Ordinal);

    private static Document? Located(Solution after, string root, string error) =>
        PathOf(error) is { Length: > 0 } relative
        && after.GetDocumentIdsWithFilePath(Path.Combine(root, relative)) is [var id, ..]
            ? after.GetDocument(id)
            : null;

    private static string? Declaring(SyntaxNode syntax, SemanticModel model, TextSpan line, CancellationToken cancellationToken)
    {
        var containing = syntax.FindNode(line, getInnermostNodeForTie: true)
            .AncestorsAndSelf()
            .OfType<MemberDeclarationSyntax>()
            .FirstOrDefault(node => node is not BaseTypeDeclarationSyntax);

        return containing is not null && model.GetDeclaredSymbol(containing, cancellationToken) is { } symbol
            ? SymbolLookup.Addressable(symbol)
            : null;
    }

    private static async Task<string?> ContainingAsync(
            Solution after,
            string root,
            string error,
            int line,
            CancellationToken cancellationToken)
    {
        if (Located(after, root, error) is not { } document)
            return null;

        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);

        if (line < 1 || line > text.Lines.Count)
            return null;

        var syntax = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);

        return syntax is null || model is null
            ? null
            : Declaring(syntax, model, text.Lines[line - 1].Span, cancellationToken);
    }

    private static async Task<string[]?> CallerHintAsync(
            Solution after,
            string root,
            string[] errors,
            Dictionary<string, List<int>> lines,
            CancellationToken cancellationToken)
    {
        if (errors.Length is 0)
            return null;

        var callers = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var error in errors)
        {
            if (!IsCallShape(error) || !lines.TryGetValue(error, out var at))
                return null;

            if (!await GatherAsync(after, root, error, at, callers, cancellationToken).ConfigureAwait(false))
                return null;
        }

        return callers.Count is 0 or > MaxCallerHints ? null : [.. callers];
    }

    private static void Note(Dictionary<string, List<int>> lines, string key, int line)
    {
        if (!lines.TryGetValue(key, out var at))
            lines[key] = at = [with(1)];

        if (at.Count <= MaxCallerHints && !at.Contains(line))
            at.Add(line);
    }

    private static async Task<bool> GatherAsync(
        Solution after,
        string root,
        string error,
        List<int> lines,
        SortedSet<string> callers,
        CancellationToken cancellationToken)
    {
        foreach (var line in lines)
        {
            if (await ContainingAsync(after, root, error, line, cancellationToken).ConfigureAwait(false) is not { } caller)
                return false;

            callers.Add(caller);
        }

        return true;
    }

    private static TerseError? Blocked(GateReport? report, PolicyVerdict policy, string tool) => report switch
    {
        { NewErrors.Length: > 0 } => Restored(Errors.CompileRegression(report.NewErrors, report.Hints, tool), report.Restore),
        _ => policy.Blocks ? Errors.PolicyViolation(policy) : null,
    };

    private static void Policy(ResponseBuilder response, PolicyVerdict policy, EditOptions options)
    {
        foreach (var line in policy.Lines(options.DryRun))
            response.Line(line);

        foreach (var skipped in options.Verbose ? policy.Skipped : [])
            response.Note("policy skipped " + skipped);
    }

    private static string[]? Collided(string[] errors, ImmutableArray<string> usings)
    {
        if (errors.Length is 0 || usings.IsDefaultOrEmpty || !errors.All(IsAmbiguity))
            return null;

        var blamed = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var space in usings)
        {
            if (errors.Any(error => Names(error, space)))
                blamed.Add(space);
        }

        return blamed.Count is 0 ? null : [.. blamed];
    }

    private static bool IsAmbiguity(string error) => error.StartsWith("CS0104", StringComparison.Ordinal);

    private static bool Names(string error, string space) => error.Contains("'" + space + ".", StringComparison.Ordinal);

    private static int Counted(Dictionary<string, int> bucket, Dictionary<string, List<int>> lines, Diagnostic diagnostic, string root, DiagnosticSeverity severity) =>
        diagnostic.Severity == severity ? Record(bucket, lines, diagnostic, root) : 0;

    private static void Informed(ResponseBuilder response, GateReport report, bool verbose)
    {
        if (report.NewInfos.Length is 0)
            return;

        var named = string.Join(Separator, report.NewInfos.Take(MaxNewWarnings));

        response.Note(verbose
            ? string.Create(CultureInfo.InvariantCulture, $"info={report.NewInfos.Length} introduced  {named}")
            : string.Create(CultureInfo.InvariantCulture, $"info={report.NewInfos.Length} introduced - compiler tier only, analyzers are NOT run here; verbose=true names them, and analyze changed=true severity=info reports the CA and IDE rules over exactly the files this task changed, in ONE call"));
    }

    private const string Separator = ", ";

    private static bool IsUnimplemented(string key) =>
            key.StartsWith("CS0535 ", StringComparison.Ordinal) || key.StartsWith("CS0534 ", StringComparison.Ordinal);

    private static string[]? ImplementerHint(string[] errors)
    {
        if (errors.Length is 0)
            return null;

        var types = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var error in errors)
        {
            if (!IsUnimplemented(error) || Quoted(error) is not { Length: > 0 } type)
                return null;

            types.Add(type);
        }

        return types.Count is 0 ? null : [.. types];
    }

    private static bool IsUnwrittenField(string key) =>
            key.StartsWith("CS0649 ", StringComparison.Ordinal) || key.StartsWith("CS0169 ", StringComparison.Ordinal);

    private static string[]? FieldHint(string[] errors)
    {
        if (errors.Length is 0)
            return null;

        var fields = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var error in errors)
        {
            if (!IsUnwrittenField(error) || Quoted(error) is not { Length: > 0 } field)
                return null;

            fields.Add(field);
        }

        return fields.Count is 0 ? null : [.. fields];
    }

    private static void Advice(ResponseBuilder response, RollbackHints hints, string tool)
    {
        if (hints.Collisions is { Count: > 0 } collisions)
            response.Note(Errors.Ambiguity(collisions, tool));

        if (hints.Imports is { Count: > 0 } imports)
            response.Note(Errors.Missing(imports, tool));

        if (hints.Callers is { Count: > 0 } callers)
            response.Note(Errors.CallerBatch(callers));

        if (hints.Implementers is { Count: > 0 } implementers)
            response.Note(Errors.Unimplemented(implementers, tool));

        if (hints.Fields is { Count: > 0 } fields)
            response.Note(Errors.Unassigned(fields, tool));

        if (hints.Undeclared is { Count: > 0 } members)
            response.Note(UndeclaredMembers.Remedy(members, tool));
    }

    private static bool IsUnusedField(string key) =>
            IsUnwrittenField(key) || key.StartsWith("CS0414 ", StringComparison.Ordinal);

    private static bool AddedField(string key, HashSet<string> introduced)
    {
        var message = key.AsSpan(key.IndexOf(": ", StringComparison.Ordinal) + 2);
        var open = message.IndexOf('\'');
        var close = open < 0 ? -1 : message[(open + 1)..].IndexOf('\'');

        if (close <= 0)
            return false;

        var name = message.Slice(open + 1, close);

        return introduced.GetAlternateLookup<ReadOnlySpan<char>>().Contains(name[(name.LastIndexOf('.') + 1)..]);
    }

    private static async Task<string[]> PendingAsync(
        Solution before,
        Solution after,
        IReadOnlyList<DocumentId> changed,
        string tool,
        string[] appeared,
        CancellationToken cancellationToken)
    {
        if (tool is not "add_member" || !Array.Exists(appeared, IsUnusedField))
            return [];

        var introduced = await IntroducedFieldsAsync(before, after, changed, cancellationToken).ConfigureAwait(false);

        return [.. appeared.Where(key => IsUnusedField(key) && AddedField(key, introduced))];
    }

    private static async Task<HashSet<string>> IntroducedFieldsAsync(
        Solution before,
        Solution after,
        IReadOnlyList<DocumentId> changed,
        CancellationToken cancellationToken)
    {
        var introduced = new HashSet<string>(StringComparer.Ordinal);

        foreach (var id in changed)
        {
            var existing = await FieldNamesAsync(before.GetDocument(id), cancellationToken).ConfigureAwait(false);

            foreach (var name in await FieldNamesAsync(after.GetDocument(id), cancellationToken).ConfigureAwait(false))
            {
                if (!existing.Remove(name))
                    introduced.Add(name);
            }
        }

        return introduced;
    }

    private static async Task<List<string>> FieldNamesAsync(Document? document, CancellationToken cancellationToken)
    {
        var root = document is null ? null : await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);

        return root is null
            ? []
            : [.. root.DescendantNodes().OfType<VariableDeclaratorSyntax>().Where(variable => variable.Parent?.Parent is FieldDeclarationSyntax).Select(variable => variable.Identifier.ValueText)];
    }

    private static void Deferred(ResponseBuilder response, GateReport report, bool dryRun)
    {
        var outcome = dryRun ? "would be applied" : "was applied";

        response.Note(string.Create(
            CultureInfo.InvariantCulture,
            $"PENDING {report.Pending.Length} field(s) this edit adds that nothing uses yet; the edit {outcome}, not rolled back"));

        foreach (var pending in report.Pending)
            response.Note(pending);

        response.Note("remedy: add the member that uses it next - the project does not build until it lands");
    }

    private static TerseError Restored(TerseError error, string? restore) =>
        restore is null ? error : error with { Remedy = restore + "; " + error.Remedy };

    private static string? RestoreHint(Solution after, IReadOnlyList<DocumentId> changed, string root, string[] regressions) =>
        regressions.Length > 0
        && Array.TrueForAll(regressions, key => IsMissingName(key) || UnresolvedName(key))
        && Erroring(after, root, regressions[0], changed) is { FilePath: { Length: > 0 } project }
        && UnrestoredProjects.IsUnrestored(project)
            ? string.Create(CultureInfo.InvariantCulture, $"restore=missing - {Path.GetFileName(project.AsSpan())} has no project.assets.json, so its package types and generated global usings do not resolve; build once, then load_workspace reload=true and retry")
            : null;

    internal static TerseError Rejection(LoadedWorkspace workspace) =>
        workspace.TakeOvertaken() is { Length: > 0 } overtaken
            ? Errors.Overtaken([.. overtaken.Select(path => PositionFormat.Relative(workspace.Root, path))])
            : Errors.EditConflict("the workspace rejected the change");

    internal static bool BodyOnly(SyntaxNode before, SyntaxNode after) =>
        SyntaxFactory.AreEquivalent(before, after, topLevel: true) && !DeclaresStruct(after) && SameNullableContext(before, after);

    private static bool DeclaresStruct(SyntaxNode root) => root
        .DescendantNodes(static node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax or TypeDeclarationSyntax)
        .Any(static node => node.IsKind(SyntaxKind.StructDeclaration) || node.IsKind(SyntaxKind.RecordStructDeclaration));

    private static async Task<bool> SameShapeAsync(Document? before, Document? after, CancellationToken cancellationToken)
    {
        if (before is not { Project.Language: LanguageNames.CSharp } || after is null)
            return false;

        var beforeRoot = await before.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        var afterRoot = await after.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);

        return beforeRoot is not null && afterRoot is not null && BodyOnly(beforeRoot, afterRoot);
    }

    private static async Task<bool> GeneratedSameShapeAsync(Project? before, Project? after, CancellationToken cancellationToken)
    {
        if (before is null || after is null)
            return false;

        var previous = await before.GetSourceGeneratedDocumentsAsync(cancellationToken).ConfigureAwait(false);
        var matched = 0;

        foreach (var document in await after.GetSourceGeneratedDocumentsAsync(cancellationToken).ConfigureAwait(false))
        {
            if (!await SameShapeAsync(await before.GetSourceGeneratedDocumentAsync(document.Id, cancellationToken).ConfigureAwait(false), document, cancellationToken).ConfigureAwait(false))
                return false;

            matched++;
        }

        return matched == previous.Count();
    }

    internal static async Task<ProjectId[]?> NarrowedAsync(Solution before, Solution after, IReadOnlyList<DocumentId> changed, CancellationToken cancellationToken)
    {
        var shape = await ChangedShapeAsync(before, after, changed, cancellationToken).ConfigureAwait(false);

        if (shape is Shape.Declaration)
            return null;

        ProjectId[] projects = [.. changed.Select(static id => id.ProjectId).Distinct()];

        foreach (var projectId in projects)
        {
            if (!await GeneratedSameShapeAsync(before.GetProject(projectId), after.GetProject(projectId), cancellationToken).ConfigureAwait(false))
                return null;
        }

        return shape is Shape.Body || await DependentsUnobservedAsync(before, after, changed, projects, cancellationToken).ConfigureAwait(false) ? projects : null;
    }

    private static bool SameNullableContext(SyntaxNode before, SyntaxNode after) =>
        NullableDirectives(before).SequenceEqual(NullableDirectives(after), StringComparer.Ordinal);

    private static IEnumerable<string> NullableDirectives(SyntaxNode root) =>
        root.DescendantTrivia(descendIntoTrivia: true).Where(static trivia => trivia.IsKind(SyntaxKind.NullableDirectiveTrivia)).Select(static trivia => trivia.ToString());

    private enum Shape
    {
        Body,
        AttributeLiteral,
        Declaration,
    }

    private static async Task<bool> InertAsync(Document after, AttributeSyntax[] changed, CancellationToken cancellationToken)
    {
        if (changed.Length is 0 || await after.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is not { } model)
            return false;

        foreach (var attribute in changed)
        {
            if (!AttributeLiterals.Inert(model.GetSymbolInfo(attribute, cancellationToken).Symbol?.ContainingType))
                return false;
        }

        return true;
    }

    private static async Task<Shape> AttributeLiteralOnlyAsync(Document after, SyntaxNode beforeRoot, SyntaxNode afterRoot, CancellationToken cancellationToken) =>
        BodyOnly(AttributeLiterals.Masked(beforeRoot), AttributeLiterals.Masked(afterRoot))
        && await InertAsync(after, AttributeLiterals.Changed(beforeRoot, afterRoot), cancellationToken).ConfigureAwait(false)
            ? Shape.AttributeLiteral
            : Shape.Declaration;

    private static async Task<Shape> DocumentShapeAsync(Document? before, Document? after, CancellationToken cancellationToken)
    {
        if (before is not { Project.Language: LanguageNames.CSharp } || after is null)
            return Shape.Declaration;

        var beforeRoot = await before.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        var afterRoot = await after.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);

        return beforeRoot is null || afterRoot is null
            ? Shape.Declaration
            : BodyOnly(beforeRoot, afterRoot)
                ? Shape.Body
                : await AttributeLiteralOnlyAsync(after, beforeRoot, afterRoot, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<Shape> ChangedShapeAsync(Solution before, Solution after, IReadOnlyList<DocumentId> changed, CancellationToken cancellationToken)
    {
        var widest = Shape.Body;

        foreach (var id in changed)
        {
            var shape = await DocumentShapeAsync(before.GetDocument(id), after.GetDocument(id), cancellationToken).ConfigureAwait(false);

            if (shape is Shape.Declaration)
                return shape;

            widest = shape > widest ? shape : widest;
        }

        return widest;
    }

    private static async Task<bool> SameGeneratedTextAsync(Project? before, Project? after, CancellationToken cancellationToken)
    {
        if (before is null || after is null)
            return false;

        var previous = await before.GetSourceGeneratedDocumentsAsync(cancellationToken).ConfigureAwait(false);
        var matched = 0;

        foreach (var document in await after.GetSourceGeneratedDocumentsAsync(cancellationToken).ConfigureAwait(false))
        {
            if (await before.GetSourceGeneratedDocumentAsync(document.Id, cancellationToken).ConfigureAwait(false) is not { } counterpart
                || !(await counterpart.GetTextAsync(cancellationToken).ConfigureAwait(false)).ContentEquals(await document.GetTextAsync(cancellationToken).ConfigureAwait(false)))
            {
                return false;
            }

            matched++;
        }

        return matched == previous.Count();
    }

    private static async Task<bool> DependentsUnobservedAsync(Solution before, Solution after, IReadOnlyList<DocumentId> changed, ProjectId[] edited, CancellationToken cancellationToken)
    {
        foreach (var id in Affected(before, changed))
        {
            if (Array.IndexOf(edited, id) < 0 && !await SameGeneratedTextAsync(before.GetProject(id), after.GetProject(id), cancellationToken).ConfigureAwait(false))
                return false;
        }

        return true;
    }

    internal static ProjectId[] Dependents(Solution solution, IReadOnlyList<DocumentId> changed) =>
        [.. Affected(solution, changed).Except(changed.Select(static id => id.ProjectId))];

    public static void ForgetErrorSites(string root) => ErrorSites.Forget(root);

    private static Result<string> Forgotten(string root, TerseError failure)
    {
        ErrorSites.Forget(root);

        return Result.Fail<string>(failure);
    }
}
