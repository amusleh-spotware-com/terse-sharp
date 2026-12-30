using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TerseSharp.Core;

internal static class ProjectDiagnostics
{
    public static ImmutableArray<DiagnosticAnalyzer> Analyzers(Project project) =>
        [.. project.AnalyzerReferences.SelectMany(reference => reference.GetAnalyzers(project.Language))];

    private static bool Produces(DiagnosticAnalyzer analyzer, IReadOnlyList<string> ids) =>
        AnalyzerReadings.Reported(analyzer).Any(descriptor => DiagnosticIds.MatchesAny(descriptor.Id, ids));

    public static ImmutableArray<DiagnosticAnalyzer> Producing(Project project, IReadOnlyList<string> ids) =>
        ids.Count is 0 ? Analyzers(project) : [.. Analyzers(project).Where(analyzer => Produces(analyzer, ids))];

    public static ImmutableArray<DiagnosticAnalyzer> Suppressing(Project project, IReadOnlyList<string> ids) =>
        [.. Analyzers(project).OfType<DiagnosticSuppressor>().Where(suppressor => AnalyzerReadings.Suppressed(suppressor).Any(descriptor => DiagnosticIds.MatchesAny(descriptor.SuppressedDiagnosticId, ids)))];

    public static async Task<ImmutableArray<Diagnostic>> InFilesAsync(
        Project project,
        IReadOnlySet<string> files,
        Func<string, bool> isAsked,
        CancellationToken cancellationToken)
    {
        var compilation = await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false);
        ImmutableArray<DiagnosticAnalyzer> analyzers = [.. Analyzers(project).Where(analyzer => AnalyzerReadings.Reported(analyzer).Any(descriptor => isAsked(descriptor.Id)))];

        return compilation is null || analyzers.IsEmpty
            ? []
            : await ScopedAnalysis.FindAsync(await FileScope.OfAsync(project, compilation, files, cancellationToken).ConfigureAwait(false), analyzers, cancellationToken).ConfigureAwait(false);
    }

    internal static IEnumerable<DiagnosticDescriptor> Descriptors(Project project) =>
        Analyzers(project).SelectMany(static analyzer => AnalyzerReadings.Reported(analyzer));

    public static string[] Unsupported(IEnumerable<Project> projects, IReadOnlyList<string> ids, IEnumerable<Diagnostic> found, IEnumerable<string> emitted)
    {
        if (ids.Count is 0)
            return [];

        var declared = new HashSet<string>(emitted, StringComparer.OrdinalIgnoreCase);

        foreach (var project in projects)
        {
            foreach (var analyzer in Analyzers(project))
            {
                foreach (var descriptor in AnalyzerReadings.Reported(analyzer))
                    declared.Add(descriptor.Id);
            }
        }

        foreach (var diagnostic in found)
            declared.Add(diagnostic.Id);

        return [.. ids.Where(id => !DiagnosticIds.IsDeclared(id, declared) && !DiagnosticIds.IsCompilerId(id) && !DiagnosticIds.IsDeadCodeId(id))];
    }
}
