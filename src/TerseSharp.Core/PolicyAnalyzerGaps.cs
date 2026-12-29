using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class PolicyAnalyzerGaps
{
    public static IEnumerable<string> OnAGate(IEnumerable<Project> projects, PolicyOptions options) => options.AnalyzerActions().Count is 0
        ? []
        : projects
            .DistinctBy(PolicyAnalyzerNotes.PlaceOf)
            .SelectMany(project => AnalyzerReadings.Unreadable(project)
                .Select(static fault => PolicyAnalyzerFaults.Text(fault.Analyzer, fault.Cause))
                .Prepend(Absent(project, options)))
            .OfType<string>()
            .Distinct(StringComparer.Ordinal);

    public static string? Absent(Project project, PolicyOptions options)
    {
        var declared = PolicyAnalyzerNotes.IdsOf(project);
        string[] ids = [.. Named(options).Where(id => !declared.Contains(id))];

        return ids is [] ? null : $"not judged: {string.Join(", ", ids)} - no analyzer {project.Name} references declares them";
    }

    public static string? Late(Project project, PolicyOptions options)
    {
        var declared = ProjectDiagnostics.Descriptors(project).ToLookup(static descriptor => descriptor.Id, StringComparer.OrdinalIgnoreCase);
        string[] ids = [.. Named(options).Where(id => declared.Contains(id) && declared[id].All(IsLate))];

        return ids is [] ? null : $"not judged on an edit: {string.Join(", ", ids)} - only a whole compilation reports them; analyze ids={string.Join(',', ids)} judges them";
    }

    private static IEnumerable<string> Named(PolicyOptions options) => options.Analyzers
        .Where(static entry => entry.Value is not PolicyAction.Off)
        .Select(static entry => entry.Key)
        .Order(StringComparer.Ordinal);

    private static bool IsLate(DiagnosticDescriptor descriptor) =>
        descriptor.CustomTags.Contains(WellKnownDiagnosticTags.CompilationEnd, StringComparer.Ordinal);
}
