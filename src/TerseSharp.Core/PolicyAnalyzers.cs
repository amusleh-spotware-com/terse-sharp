using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using TerseSharp.Core.CodeRules;
using TerseSharp.Core.Impact;

namespace TerseSharp.Core;

internal static class PolicyAnalyzers
{
    public static readonly TimeSpan Budget = TimeSpan.FromSeconds(3);

    private static readonly FrozenSet<string> QueryIds =
        FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "CA1304", "CA1305", "CA1307", "CA1309", "CA1310", "CA1311", "CA1862", "MA0006", "MA0011", "RCS1155");

    public static async Task<PolicyScan> IntroducedAsync(PolicyTarget before, PolicyTarget after, PolicyOptions options, TimeSpan budget, CancellationToken cancellationToken)
    {
        var wanted = PolicyAnalyzerIds.From(options);

        if (wanted.IsEmpty)
            return new([], [], []);

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var run = new AnalyzerRun(options, wanted, new PolicyAnalyzerFaults(), deadline.Token);

        deadline.CancelAfter(budget);

        try
        {
            var (held, current) = await PairAsync(before, after, run).ConfigureAwait(false);

            return new(after.Introduced(held, current), [.. PolicyAnalyzerNotes.Undeclared(after, options), .. run.Faults.Told(after)], []);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new([], [.. PolicyAnalyzerNotes.Unjudged(after, wanted, budget), .. run.Faults.Told(after)], []);
        }
    }

    public static async Task<ImmutableArray<Diagnostic>> ReportedAsync(Project project, Compilation compilation, ImmutableArray<DiagnosticAnalyzer> analyzers, PolicyAnalyzerIds wanted, CancellationToken cancellationToken)
    {
        var reported = await ProjectDiagnostics.RunAsync(compilation, project, analyzers, cancellationToken).ConfigureAwait(false);
        var asked = await AskedAsync(project, compilation, wanted, cancellationToken).ConfigureAwait(false);
        var held = reported.ToLookup(static diagnostic => (diagnostic.Id, diagnostic.Location));
        var raised = asked.Where(diagnostic => held[(diagnostic.Id, diagnostic.Location)].All(known => known.Severity < diagnostic.Severity)).ToArray();
        var replaced = raised.Select(static diagnostic => (diagnostic.Id, diagnostic.Location)).ToHashSet();

        return [.. reported.Where(diagnostic => !replaced.Contains((diagnostic.Id, diagnostic.Location))), .. raised];
    }

    private static async Task<ImmutableArray<Diagnostic>> AskedAsync(Project project, Compilation compilation, PolicyAnalyzerIds wanted, CancellationToken cancellationToken)
    {
        var analyzers = wanted.IsEmpty ? [] : ProjectDiagnostics.Producing(project, wanted.Actions.Keys);

        if (analyzers.IsEmpty)
            return [];

        var found = await ProjectDiagnostics
            .RunAsync(wanted.Enabled(compilation), project, [.. analyzers, .. ProjectDiagnostics.Suppressing(project, wanted.Actions.Keys)], cancellationToken)
            .ConfigureAwait(false);

        var declared = DeclaredSeverities.Of(project, compilation);

        return
        [
            .. found
                .Where(diagnostic => wanted.Judges(diagnostic, declared, cancellationToken))
                .GroupBy(static diagnostic => diagnostic.Location.SourceTree)
                .SelectMany(inFile => OutsideQueries(inFile, compilation, cancellationToken)),
        ];
    }

    private static IEnumerable<Diagnostic> OutsideQueries(IGrouping<SyntaxTree?, Diagnostic> inFile, Compilation compilation, CancellationToken cancellationToken)
    {
        if (inFile.Key is not { } tree || !inFile.Any(static diagnostic => QueryIds.Contains(diagnostic.Id)))
            return inFile;

        var context = new RuleContext(PolicyOptions.Off, compilation.GetSemanticModel(tree)) { Token = cancellationToken };

        return inFile.Where(diagnostic => !IsQueryFalseAlarm(diagnostic, context));
    }

    private static async Task<(List<PolicyFinding> Held, List<PolicyFinding> Current)> PairAsync(PolicyTarget before, PolicyTarget after, AnalyzerRun run)
    {
        var current = await FoundAsync(after, run).ConfigureAwait(false);

        return (current is [] ? [] : await FoundAsync(before, run).ConfigureAwait(false), current);
    }

    private static async Task<List<PolicyFinding>> FoundAsync(PolicyTarget target, AnalyzerRun run)
    {
        List<PolicyFinding> found = [];

        foreach (var document in target.Documents())
        {
            if (await document.ModelAsync(run.Token).ConfigureAwait(false) is { } model)
                found.AddRange(await FoundAsync(document, model, PositionFormat.Relative(target.Root, document.FilePath), run).ConfigureAwait(false));
        }

        return found;
    }

    private static async Task<PolicyFinding[]> FoundAsync(Document document, SemanticModel model, string path, AnalyzerRun run)
    {
        if (AnalyzerFindings.TryHeld(model, run.Options, path, out var held))
            return held;

        List<PolicyFinding> found = [];

        foreach (var diagnostic in await DiagnosticsAsync(document, model, run).ConfigureAwait(false))
            found.Add(await FindingAsync(diagnostic, path, run.Wanted.Actions[diagnostic.Id], run.Token).ConfigureAwait(false));

        return new AnalyzerFindings(run.Options, path, [.. found]).KeptFor(model);
    }

    private static async Task<IEnumerable<Diagnostic>> DiagnosticsAsync(Document document, SemanticModel model, AnalyzerRun run)
    {
        var analyzers = PolicyAnalyzerSet.For(document.Project, run.Options).Analyzers;

        if (analyzers.IsEmpty)
            return [];

        var enabled = run.Wanted.Enabled(model.Compilation);
        var driver = enabled.WithAnalyzers(analyzers, run.Settings(document.Project));
        var syntax = await driver.GetAnalyzerSyntaxDiagnosticsAsync(model.SyntaxTree, run.Token).ConfigureAwait(false);
        var semantic = await driver.GetAnalyzerSemanticDiagnosticsAsync(enabled.GetSemanticModel(model.SyntaxTree), filterSpan: null, run.Token).ConfigureAwait(false);
        var context = new RuleContext(PolicyOptions.Off, model) { Token = run.Token };
        var declared = DeclaredSeverities.Of(document.Project, model.Compilation);

        return syntax.Concat(semantic).Where(diagnostic => run.Wanted.Judges(diagnostic, declared, run.Token) && !IsQueryFalseAlarm(diagnostic, context));
    }

    private static bool IsQueryFalseAlarm(Diagnostic diagnostic, RuleContext context) =>
        QueryIds.Contains(diagnostic.Id)
        && diagnostic.Location.SourceTree?.GetRoot(context.Token).FindNode(diagnostic.Location.SourceSpan) is { } node
        && RuleGuards.IsInQuery(node, context);

    private static async Task<PolicyFinding> FindingAsync(Diagnostic diagnostic, string path, PolicyAction action, CancellationToken cancellationToken)
    {
        var position = diagnostic.Location.GetLineSpan().StartLinePosition;
        var root = await diagnostic.Location.SourceTree!.GetRootAsync(cancellationToken).ConfigureAwait(false);

        return new(PolicyRule.Analyzer, action, path, position.Line + 1, position.Character + 1, DeclarationName.Of(root.FindNode(diagnostic.Location.SourceSpan)), diagnostic.GetMessage(CultureInfo.InvariantCulture), "", "")
        {
            Code = diagnostic.Id,
            Fix = "",
        };
    }

    private sealed record AnalyzerRun(PolicyOptions Options, PolicyAnalyzerIds Wanted, PolicyAnalyzerFaults Faults, CancellationToken Token)
    {
        public CompilationWithAnalyzersOptions Settings(Project project) =>
            new(project.AnalyzerOptions, onAnalyzerException: (cause, analyzer, _) => Faults.Add(analyzer, cause), concurrentAnalysis: true, logAnalyzerExecutionTime: false);
    }
}
