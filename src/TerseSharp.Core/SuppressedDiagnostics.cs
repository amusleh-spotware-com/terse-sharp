using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TerseSharp.Core;

internal static class SuppressedDiagnostics
{
    private static readonly ConditionalWeakTable<IReadOnlyList<AnalyzerReference>, DiagnosticSuppressor[]> SuppressorsByReferences = [];
    private static readonly ConditionalWeakTable<Compilation, Task<ImmutableArray<Diagnostic>>> SuppressedByCompilation = [];
    private static readonly ConditionalWeakTable<Compilation, StrongBox<ImmutableArray<Diagnostic>>> ReportedByCompilation = [];

    public static bool Diagnosed(Compilation compilation) => ReportedByCompilation.TryGetValue(compilation, out _);

    private static ImmutableArray<Diagnostic> Reported(Compilation compilation, CancellationToken cancellationToken)
    {
        if (ReportedByCompilation.TryGetValue(compilation, out var known))
            return known.Value;

        var reported = UnawaitedCalls.AsABuildReports(compilation, compilation.GetDiagnostics(cancellationToken), cancellationToken);

        ReportedByCompilation.AddOrUpdate(compilation, new StrongBox<ImmutableArray<Diagnostic>>(reported));

        return reported;
    }

    public static ImmutableArray<Diagnostic> Reported(FileScope scope, CancellationToken cancellationToken) =>
        scope.IsWhole || Diagnosed(scope.Compilation) || FileDiagnostics.Of(scope, cancellationToken) is not { IsDefault: false } inFiles
            ? Reported(scope.Compilation, cancellationToken)
            : UnawaitedCalls.AsABuildReports(scope.Compilation, inFiles, cancellationToken);

    public static async Task<ImmutableArray<Diagnostic>> CompilerAsync(FileScope scope, CancellationToken cancellationToken) =>
        Reported(scope, cancellationToken) is var reported && Suppressing(scope.Project, reported).IsEmpty
            ? reported
            : await CompilerAsync(scope.Project, scope.Compilation, cancellationToken).ConfigureAwait(false);

    public static async Task<ImmutableArray<Diagnostic>> CompilerAsync(Project project, Compilation compilation, CancellationToken cancellationToken)
    {
        var reported = Reported(compilation, cancellationToken);
        var suppressors = Suppressing(project, reported);

        if (suppressors.IsEmpty)
            return reported;

        var suppressed = SuppressedByCompilation.GetValue(compilation, _ => RunAsync(project, compilation, suppressors));

        return await suppressed.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<ImmutableArray<Diagnostic>> RunAsync(Project project, Compilation compilation, ImmutableArray<DiagnosticAnalyzer> suppressors)
    {
        var options = new CompilationWithAnalyzersOptions(
            project.AnalyzerOptions,
            onAnalyzerException: null,
            concurrentAnalysis: true,
            logAnalyzerExecutionTime: false);

        var reported = await compilation.WithAnalyzers(suppressors, options).GetAllDiagnosticsAsync(CancellationToken.None).ConfigureAwait(false);

        return UnawaitedCalls.AsABuildReports(compilation, reported, CancellationToken.None);
    }

    private static ImmutableArray<DiagnosticAnalyzer> Suppressing(Project project, ImmutableArray<Diagnostic> reported)
    {
        if (reported.IsEmpty)
            return [];

        var declared = SuppressorsByReferences.GetValue(project.AnalyzerReferences, _ => [.. ProjectDiagnostics.Analyzers(project).OfType<DiagnosticSuppressor>()]);

        if (declared.Length is 0)
            return [];

        var ids = new HashSet<string>(reported.Length, StringComparer.Ordinal);

        foreach (var diagnostic in reported)
            ids.Add(diagnostic.Id);

        return [.. declared.Where(suppressor => Suppresses(suppressor, ids))];
    }

    private static bool Suppresses(DiagnosticSuppressor suppressor, HashSet<string> ids) =>
        AnalyzerReadings.Suppressed(suppressor).Any(descriptor => ids.Contains(descriptor.SuppressedDiagnosticId));
}
