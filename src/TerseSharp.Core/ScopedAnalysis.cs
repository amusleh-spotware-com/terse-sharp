using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TerseSharp.Core;

internal static class ScopedAnalysis
{
    public static async Task<ImmutableArray<Diagnostic>> FindAsync(FileScope scope, ImmutableArray<DiagnosticAnalyzer> analyzers, CancellationToken cancellationToken) =>
        AnalyzerMemo.Of(scope).Variants.Widened is { Silent.Count: > 0 } widened
            ? [.. (await FoundAsync(widened.Over(scope), analyzers, cancellationToken).ConfigureAwait(false)).Where(widened.IsReported)]
            : await FoundAsync(scope, analyzers, cancellationToken).ConfigureAwait(false);

    internal static async Task<ImmutableArray<Diagnostic>> FoundAsync(FileScope scope, ImmutableArray<DiagnosticAnalyzer> analyzers, CancellationToken cancellationToken)
    {
        var memo = AnalyzerMemo.Of(scope);

        if (scope.IsWhole)
        {
            await EverywhereAsync(scope, analyzers, memo, cancellationToken).ConfigureAwait(false);

            return [.. analyzers.SelectMany(memo.Everywhere)];
        }

        ImmutableArray<DiagnosticAnalyzer> heard = [.. analyzers.Where(analyzer => analyzer is not DiagnosticSuppressor && AnalyzerReach.IsHeard(analyzer, scope, cancellationToken))];

        await Parallel.ForEachAsync(
            scope.Trees,
            ParallelWork.Options(cancellationToken),
            (tree, token) => new ValueTask(InFileAsync(scope, tree, heard, memo, token))).ConfigureAwait(false);

        await EverywhereAsync(scope, [.. heard.Where(memo.NeedsTheCompilation)], memo, cancellationToken).ConfigureAwait(false);

        return [.. heard.SelectMany(analyzer => memo.In(scope.Trees, analyzer))];
    }

    private static async Task EverywhereAsync(FileScope scope, ImmutableArray<DiagnosticAnalyzer> analyzers, AnalyzerMemo memo, CancellationToken cancellationToken)
    {
        if (analyzers.All(memo.IsKnownEverywhere))
            return;

        await memo.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            ImmutableArray<DiagnosticAnalyzer> pending = [.. analyzers.Where(analyzer => !memo.IsKnownEverywhere(analyzer))];

            if (pending.IsEmpty)
                return;

            var result = await Driver(scope, pending).GetAnalysisResultAsync(cancellationToken).ConfigureAwait(false);

            foreach (var analyzer in pending)
                memo.Learn(analyzer, result.GetAllDiagnostics(analyzer));
        }
        finally
        {
            memo.Gate.Release();
        }
    }

    private static async Task InFileAsync(FileScope scope, SyntaxTree tree, ImmutableArray<DiagnosticAnalyzer> heard, AnalyzerMemo memo, CancellationToken cancellationToken)
    {
        ImmutableArray<DiagnosticAnalyzer> pending = [.. heard.Where(analyzer => !memo.NeedsTheCompilation(analyzer) && !memo.IsKnownEverywhere(analyzer) && !memo.IsKnownIn(tree, analyzer))];

        if (pending.IsEmpty)
            return;

        var driver = Driver(scope, pending);
        var semantic = await driver.GetAnalysisResultAsync(scope.Compilation.GetSemanticModel(tree), filterSpan: null, cancellationToken).ConfigureAwait(false);
        var actions = semantic.AnalyzerTelemetryInfo;

        foreach (var analyzer in pending.Where(analyzer => !actions.TryGetValue(analyzer, out var counts) || AnalyzerReach.FinishesWithTheCompilation(analyzer, counts)))
            memo.Finishes(analyzer);

        ImmutableArray<DiagnosticAnalyzer> settled = [.. pending.Where(analyzer => !memo.NeedsTheCompilation(analyzer))];
        ImmutableArray<DiagnosticAnalyzer> syntactic = [.. settled.Where(analyzer => actions[analyzer].SyntaxTreeActionsCount > 0)];
        var syntax = syntactic.IsEmpty ? null : await driver.GetAnalysisResultAsync(tree, syntactic, cancellationToken).ConfigureAwait(false);

        foreach (var analyzer in settled)
            memo.Learn(tree, analyzer, [.. Found(semantic.SemanticDiagnostics, tree, analyzer), .. syntax is null ? [] : Found(syntax.SyntaxDiagnostics, tree, analyzer)]);
    }

    private static ImmutableArray<Diagnostic> Found(ImmutableDictionary<SyntaxTree, ImmutableDictionary<DiagnosticAnalyzer, ImmutableArray<Diagnostic>>> byTree, SyntaxTree tree, DiagnosticAnalyzer analyzer) =>
        byTree.TryGetValue(tree, out var byAnalyzer) && byAnalyzer.TryGetValue(analyzer, out var found) ? found : [];

    private static CompilationWithAnalyzers Driver(FileScope scope, ImmutableArray<DiagnosticAnalyzer> analyzers) => scope.Compilation.WithAnalyzers(
        [.. analyzers.Union(ProjectDiagnostics.Analyzers(scope.Project).OfType<DiagnosticSuppressor>())],
        new CompilationWithAnalyzersOptions(scope.Project.AnalyzerOptions, onAnalyzerException: null, concurrentAnalysis: true, logAnalyzerExecutionTime: false));
}
