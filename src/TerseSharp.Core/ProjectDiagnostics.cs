using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TerseSharp.Core;

internal static class ProjectDiagnostics
{
    public static ImmutableArray<DiagnosticAnalyzer> Analyzers(Project project) =>
        [.. project.AnalyzerReferences.SelectMany(reference => reference.GetAnalyzers(project.Language))];

    public static async Task<ImmutableArray<Diagnostic>> RunAsync(
        Compilation compilation,
        Project project,
        ImmutableArray<DiagnosticAnalyzer> analyzers,
        CancellationToken cancellationToken)
    {
        var options = new CompilationWithAnalyzersOptions(
            project.AnalyzerOptions,
            onAnalyzerException: null,
            concurrentAnalysis: true,
            logAnalyzerExecutionTime: false);

        return await compilation
            .WithAnalyzers(analyzers, options)
            .GetAnalyzerDiagnosticsAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public static async Task<ImmutableArray<Diagnostic>> OfProjectAsync(Project project, CancellationToken cancellationToken)
    {
        var compilation = await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false);
        var analyzers = Analyzers(project);

        return compilation is null || analyzers.IsEmpty
            ? []
            : await RunAsync(compilation, project, analyzers, cancellationToken).ConfigureAwait(false);
    }

    private static bool Produces(DiagnosticAnalyzer analyzer, IReadOnlyList<string> ids) =>
        Supported(analyzer).Any(descriptor => DiagnosticIds.MatchesAny(descriptor.Id, ids));

    public static ImmutableArray<DiagnosticAnalyzer> Producing(Project project, IReadOnlyList<string> ids) =>
        ids.Count is 0 ? Analyzers(project) : [.. Analyzers(project).Where(analyzer => Produces(analyzer, ids))];

    public static ImmutableArray<DiagnosticAnalyzer> Suppressing(Project project, IReadOnlyList<string> ids)
    {
        try
        {
            return [.. Analyzers(project).OfType<DiagnosticSuppressor>().Where(suppressor => suppressor.SupportedSuppressions.Any(descriptor => DiagnosticIds.MatchesAny(descriptor.SuppressedDiagnosticId, ids)))];
        }
        catch (Exception exception) when (exception is TypeLoadException or MissingMemberException or FileNotFoundException)
        {
            return [];
        }
    }

    public static async Task<ImmutableArray<Diagnostic>> OfProjectAsync(
        Project project,
        IReadOnlyList<string> ids,
        CancellationToken cancellationToken)
    {
        var compilation = await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false);
        var analyzers = Producing(project, ids);

        return compilation is null || analyzers.IsEmpty
            ? []
            : await RunAsync(compilation, project, analyzers, cancellationToken).ConfigureAwait(false);
    }

    internal static IEnumerable<DiagnosticDescriptor> Descriptors(Project project) =>
        Analyzers(project).SelectMany(static analyzer => Supported(analyzer));

    private static ImmutableArray<DiagnosticDescriptor> Supported(DiagnosticAnalyzer analyzer)
    {
        try
        {
            return analyzer.SupportedDiagnostics;
        }
        catch (Exception exception) when (exception is TypeLoadException or MissingMemberException or FileNotFoundException)
        {
            return [];
        }
    }

    public static string[] Unsupported(IEnumerable<Project> projects, IReadOnlyList<string> ids, IEnumerable<Diagnostic> found, IEnumerable<string> emitted)
    {
        if (ids.Count is 0)
            return [];

        var declared = new HashSet<string>(emitted, StringComparer.OrdinalIgnoreCase);

        foreach (var project in projects)
        {
            foreach (var analyzer in Analyzers(project))
            {
                foreach (var descriptor in Supported(analyzer))
                    declared.Add(descriptor.Id);
            }
        }

        foreach (var diagnostic in found)
            declared.Add(diagnostic.Id);

        return [.. ids.Where(id => !DiagnosticIds.IsDeclared(id, declared) && !DiagnosticIds.IsCompilerId(id) && !DiagnosticIds.IsDeadCodeId(id))];
    }
}
