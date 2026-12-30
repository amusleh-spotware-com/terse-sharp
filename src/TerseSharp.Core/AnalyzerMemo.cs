using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TerseSharp.Core;

internal sealed class AnalyzerMemo
{
    private static readonly ConditionalWeakTable<Compilation, AnalyzerMemo> Memos = [];

    private readonly AnalyzerOptions options;
    private readonly IReadOnlyList<AnalyzerReference> references;
    private readonly ConcurrentDictionary<DiagnosticAnalyzer, ImmutableArray<Diagnostic>> everywhere = [];
    private readonly ConcurrentDictionary<(SyntaxTree Tree, DiagnosticAnalyzer Analyzer), ImmutableArray<Diagnostic>> inFile = [];
    private readonly ConcurrentDictionary<DiagnosticAnalyzer, byte> finishing = [];

    private AnalyzerMemo(Project project) => (options, references) = (project.AnalyzerOptions, project.AnalyzerReferences);

    public SemaphoreSlim Gate { get; } = new(1, 1);

    public CompilationVariants Variants { get; } = new();

    public static AnalyzerMemo Of(FileScope scope)
    {
        if (Memos.TryGetValue(scope.Compilation, out var known) && known.Fits(scope.Project))
            return known;

        var fresh = new AnalyzerMemo(scope.Project);

        Memos.AddOrUpdate(scope.Compilation, fresh);

        return fresh;
    }

    public bool NeedsTheCompilation(DiagnosticAnalyzer analyzer) => finishing.ContainsKey(analyzer) || !AnalyzerReach.IsFileLocal(analyzer);

    public bool IsKnownEverywhere(DiagnosticAnalyzer analyzer) => everywhere.ContainsKey(analyzer);

    public bool IsKnownIn(SyntaxTree tree, DiagnosticAnalyzer analyzer) => inFile.ContainsKey((tree, analyzer));

    public void Finishes(DiagnosticAnalyzer analyzer) => finishing[analyzer] = 0;

    public void Learn(DiagnosticAnalyzer analyzer, ImmutableArray<Diagnostic> found) => everywhere[analyzer] = found;

    public void Learn(SyntaxTree tree, DiagnosticAnalyzer analyzer, ImmutableArray<Diagnostic> found) => inFile[(tree, analyzer)] = found;

    public IEnumerable<Diagnostic> Everywhere(DiagnosticAnalyzer analyzer) =>
        everywhere.TryGetValue(analyzer, out var found) ? found : [];

    public IEnumerable<Diagnostic> In(ImmutableArray<SyntaxTree> trees, DiagnosticAnalyzer analyzer) =>
        everywhere.TryGetValue(analyzer, out var all)
            ? all.Where(diagnostic => diagnostic.Location.SourceTree is { } tree && trees.Contains(tree))
            : trees.SelectMany(tree => inFile.GetValueOrDefault((tree, analyzer), []));

    private bool Fits(Project project) =>
        ReferenceEquals(options, project.AnalyzerOptions) && ReferenceEquals(references, project.AnalyzerReferences);
}
