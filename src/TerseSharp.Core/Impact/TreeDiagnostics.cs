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

    public static ImmutableArray<Diagnostic> Except(ImmutableArray<Diagnostic> reported, ImmutableArray<Diagnostic> found)
    {
        var left = found.CountBy(Named).ToDictionary();

        return [.. reported.Where(diagnostic => !PolicyGate.Take(left, Named(diagnostic)))];
    }

    private static NamedFinding Named(Diagnostic diagnostic) =>
        new(diagnostic.Id, diagnostic.Location.SourceTree?.FilePath, diagnostic.GetMessage(CultureInfo.InvariantCulture));

    private readonly record struct NamedFinding(string Id, string? Path, string Message);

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
        UnawaitedCalls.AsABuildReports(compilation, compilation.GetSemanticModel(tree).GetDiagnostics(cancellationToken: cancellationToken), cancellationToken)
            .RemoveAll(diagnostic => diagnostic.Location.SourceTree is { } other && other != tree);
}
