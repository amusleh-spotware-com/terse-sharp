using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.Core;

internal static class PolicyAnalyzers
{
    private const string MemoKey = "policy-analyzer";

    public static readonly TimeSpan Budget = TimeSpan.FromSeconds(3);

    private static readonly FrozenSet<string> QueryIds =
        FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "CA1304", "CA1305", "CA1307", "CA1309", "CA1310", "CA1311", "CA1862", "MA0006", "MA0011", "RCS1155");

    public static async Task<PolicyScan> IntroducedAsync(PolicyTarget before, PolicyTarget after, PolicyOptions options, TimeSpan budget, CancellationToken cancellationToken)
    {
        var wanted = options.AnalyzerActions();

        if (wanted.Count is 0)
            return new([], [], []);

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        deadline.CancelAfter(budget);

        try
        {
            var current = await FoundAsync(after, wanted, deadline.Token).ConfigureAwait(false);
            var held = current is [] ? [] : await FoundAsync(before, wanted, deadline.Token).ConfigureAwait(false);

            return new(PolicyGate.Introduced(held, current), Undeclared(after, options), []);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new([], [Unjudged(wanted.Count, budget)], []);
        }
    }

    private static string Unjudged(int count, TimeSpan budget) => string.Create(
        CultureInfo.InvariantCulture,
        $"{count} analyzer id(s) not judged on this edit - they passed the {budget.TotalSeconds:0} s budget; analyze reports them");

    private static async Task<List<PolicyFinding>> FoundAsync(PolicyTarget target, FrozenDictionary<string, PolicyAction> wanted, CancellationToken cancellationToken)
    {
        List<PolicyFinding> found = [];

        foreach (var document in target.Documents())
        {
            var path = PositionFormat.Relative(target.Root, document.FilePath);

            foreach (var diagnostic in await DiagnosticsAsync(document, wanted, cancellationToken).ConfigureAwait(false))
                found.Add(await FindingAsync(diagnostic, path, wanted[diagnostic.Id], cancellationToken).ConfigureAwait(false));
        }

        return found;
    }

    private static async Task<IEnumerable<Diagnostic>> DiagnosticsAsync(Document document, FrozenDictionary<string, PolicyAction> wanted, CancellationToken cancellationToken)
    {
        var analyzers = ProjectDiagnostics.Producing(document.Project, wanted.Keys);

        if (analyzers.IsEmpty || await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is not { } model)
            return [];

        var tree = model.SyntaxTree;
        var enabled = Enabled(model.Compilation, tree, wanted.Keys, cancellationToken);
        var run = enabled.WithAnalyzers([.. analyzers, .. ProjectDiagnostics.Suppressing(document.Project, wanted.Keys)], new CompilationWithAnalyzersOptions(document.Project.AnalyzerOptions, onAnalyzerException: null, concurrentAnalysis: true, logAnalyzerExecutionTime: false));
        var syntax = await run.GetAnalyzerSyntaxDiagnosticsAsync(tree, cancellationToken).ConfigureAwait(false);
        var semantic = await run.GetAnalyzerSemanticDiagnosticsAsync(enabled.GetSemanticModel(tree), filterSpan: null, cancellationToken).ConfigureAwait(false);
        var context = new RuleContext(PolicyOptions.Off, model) { Token = cancellationToken };

        return syntax.Concat(semantic).Where(diagnostic => wanted.ContainsKey(diagnostic.Id) && !IsQueryFalseAlarm(diagnostic, context));
    }

    private static bool IsQueryFalseAlarm(Diagnostic diagnostic, RuleContext context) =>
        QueryIds.Contains(diagnostic.Id)
        && diagnostic.Location.SourceTree?.GetRoot(context.Token).FindNode(diagnostic.Location.SourceSpan) is { } node
        && RuleGuards.IsInQuery(node, context);

    private static Compilation Enabled(Compilation compilation, SyntaxTree tree, IEnumerable<string> ids, CancellationToken cancellationToken)
    {
        var provider = compilation.Options.SyntaxTreeOptionsProvider;
        var kept = ids.Where(id => provider?.TryGetDiagnosticValue(tree, id, cancellationToken, out var severity) is not true || severity is not ReportDiagnostic.Suppress);

        return compilation.WithOptions(compilation.Options
            .WithSyntaxTreeOptionsProvider(null)
            .WithSpecificDiagnosticOptions(kept.Select(static id => KeyValuePair.Create(id, ReportDiagnostic.Warn)))
            .WithGeneralDiagnosticOption(ReportDiagnostic.Default));
    }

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

    private static ImmutableArray<string> Undeclared(PolicyTarget target, PolicyOptions options)
    {
        if (options.Analyzers.Count is 0)
            return [];

        var projects = target.Documents().Select(static document => document.Project).Distinct().ToArray();
        var descriptors = projects.SelectMany(ProjectDiagnostics.Descriptors).ToLookup(static descriptor => descriptor.Id, StringComparer.OrdinalIgnoreCase);

        return
        [
            .. options.Analyzers.Keys
                .Select(id => (Id: id, Reason: Reason([.. descriptors[id]])))
                .Where(static entry => entry.Reason is not null && OfferMemo.First(MemoKey, entry.Id))
                .Select(static entry => entry.Id + " " + entry.Reason),
        ];
    }

    private static string? Reason(DiagnosticDescriptor[] descriptors) => descriptors switch
    {
        [] => "is declared by no analyzer this project references, so it was not judged",
        _ when descriptors.All(static descriptor => descriptor.CustomTags.Contains(WellKnownDiagnosticTags.CompilationEnd, StringComparer.Ordinal)) =>
            "is reported only when a whole compilation ends, so an edit cannot judge it - analyze does",
        _ => null,
    };
}
