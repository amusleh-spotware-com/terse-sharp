using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal static class TreeDiagnostics
{
    private static readonly ConditionalWeakTable<Compilation, ConcurrentDictionary<SyntaxTree, ImmutableArray<Diagnostic>>> Judged = [];

    public static ImmutableArray<Diagnostic> Within(ImmutableArray<Diagnostic> reported, SyntaxTree[] trees) =>
        reported.RemoveAll(diagnostic => !IsIn(diagnostic, trees));

    public static ImmutableArray<Diagnostic> Without(ImmutableArray<Diagnostic> reported, SyntaxTree[] trees) =>
        reported.RemoveAll(diagnostic => IsIn(diagnostic, trees));

    public static ImmutableArray<Diagnostic> Of(Compilation compilation, SyntaxTree[] trees, CancellationToken cancellationToken)
    {
        var judged = Judged.GetOrAdd(compilation, static _ => []);
        var found = new ImmutableArray<Diagnostic>[trees.Length];

        Parallel.For(
            0,
            trees.Length,
            ParallelWork.Options(cancellationToken),
            index => found[index] = judged.GetOrAdd(trees[index], static (tree, state) => Of(state.compilation, tree, state.cancellationToken), (compilation, cancellationToken)));

        return [.. found.SelectMany(static diagnostics => diagnostics)];
    }

    private static bool IsIn(Diagnostic diagnostic, SyntaxTree[] trees) =>
        diagnostic.Location.SourceTree is { } tree && Array.Exists(trees, judged => judged == tree || (tree.FilePath.Length > 0 && string.Equals(judged.FilePath, tree.FilePath, StringComparison.Ordinal)));

    private static ImmutableArray<Diagnostic> Of(Compilation compilation, SyntaxTree tree, CancellationToken cancellationToken) =>
        UnawaitedCalls.AsABuildReports(compilation, compilation.GetSemanticModel(tree).GetDiagnostics(cancellationToken: cancellationToken), cancellationToken);
}
