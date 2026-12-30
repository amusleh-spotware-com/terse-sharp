using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class PolicyAnalyzerGaps
{
    public static IEnumerable<string> OnAGate(IEnumerable<Project> projects, PolicyOptions options) => options.AnalyzerActions().Count is 0
        ? []
        : projects
            .DistinctBy(PolicyAnalyzerNotes.PlaceOf)
            .SelectMany(project => PolicyAnalyzerSet.Unreadable(project)
                .Select(static fault => PolicyAnalyzerFaults.Text(fault.Analyzer, fault.Cause))
                .Prepend(Absent(project, options)))
            .OfType<string>()
            .Distinct(StringComparer.Ordinal);

    public static string? Absent(Project project, PolicyOptions options)
    {
        var ids = PolicyAnalyzerSet.For(project, options).Absent;

        return ids is [] ? null : $"not judged: {string.Join(", ", ids)} - no analyzer {project.Name} references declares them";
    }

    public static string? Late(Project project, PolicyOptions options)
    {
        var ids = PolicyAnalyzerSet.For(project, options).Late;

        return ids is [] ? null : $"not judged on an edit: {string.Join(", ", ids)} - only a whole compilation reports them; analyze ids={string.Join(',', ids)} judges them";
    }
}
