using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class PolicyAnalyzerNotes
{
    public static IEnumerable<Project> ProjectsOf(PolicyTarget target) =>
        target.Documents().Select(static document => document.Project).DistinctBy(static project => project.Id);

    public static IEnumerable<string> Unjudged(PolicyTarget target, PolicyAnalyzerIds wanted, TimeSpan budget) => ProjectsOf(target)
        .DistinctBy(PlaceOf)
        .SelectMany(project => Due(project, 0, [Overdue(project, wanted, budget)]));

    public static IEnumerable<string> Undeclared(PolicyTarget target, PolicyOptions options) => options.Analyzers.Count is 0
        ? []
        : ProjectsOf(target)
            .DistinctBy(PlaceOf)
            .SelectMany(project => Due(project, options.Revision, [PolicyAnalyzerGaps.Absent(project, options), PolicyAnalyzerGaps.Late(project, options)]));

    private static IEnumerable<string> Due(Project project, long revision, IEnumerable<string?> notes) => notes
        .OfType<string>()
        .Where(note => PrintedOnce.IsDue(string.Create(CultureInfo.InvariantCulture, $"{revision}|{project.Solution.FilePath}|{PlaceOf(project)}|{note}"), note));

    private static string? Overdue(Project project, PolicyAnalyzerIds wanted, TimeSpan budget) => IdsOf(project).Count(wanted.Actions.ContainsKey) is > 0 and var count
        ? string.Create(
            CultureInfo.InvariantCulture,
            $"{count} analyzer id(s) not judged on this edit - they passed the {budget.TotalSeconds:0} s budget in {project.Name}, which is said once per project; analyze ids= judges the ids you name")
        : null;

    public static string PlaceOf(Project project) => project.FilePath ?? project.Name;

    public static HashSet<string> IdsOf(Project project) =>
        ProjectDiagnostics.Descriptors(project).Select(static descriptor => descriptor.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
}
