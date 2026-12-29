using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class PolicyAnalyzerNotes
{
    private const string UndeclaredKey = "policy-analyzer";

    private const string BudgetKey = "policy-analyzer-budget";

    public static IEnumerable<Project> ProjectsOf(PolicyTarget target) =>
        target.Documents().Select(static document => document.Project).DistinctBy(static project => project.Id);

    public static IEnumerable<string> Unjudged(PolicyTarget target, PolicyAnalyzerIds wanted, TimeSpan budget) => ProjectsOf(target)
        .DistinctBy(PlaceOf)
        .Select(project => (Project: project, Count: IdsOf(project).Count(wanted.Actions.ContainsKey)))
        .Where(static entry => entry.Count > 0 && OfferMemo.First(BudgetKey, PlaceOf(entry.Project)))
        .Select(entry => string.Create(
            CultureInfo.InvariantCulture,
            $"{entry.Count} analyzer id(s) not judged on this edit - they passed the {budget.TotalSeconds:0} s budget in {entry.Project.Name}, which is said once per project; analyze ids= judges the ids you name"));

    public static IEnumerable<string> Undeclared(PolicyTarget target, PolicyOptions options)
    {
        if (options.Analyzers.Count is 0)
            return [];

        var descriptors = ProjectsOf(target).SelectMany(ProjectDiagnostics.Descriptors).ToLookup(static descriptor => descriptor.Id, StringComparer.OrdinalIgnoreCase);
        var solution = target.Solution.FilePath;

        return options.Analyzers.Keys
            .Select(id => (Id: id, Reason: Reason(id, [.. descriptors[id]])))
            .Where(entry => entry.Reason is not null && OfferMemo.First(UndeclaredKey, solution + "|" + entry.Id))
            .Select(static entry => entry.Id + " " + entry.Reason);
    }

    private static string PlaceOf(Project project) => project.FilePath ?? project.Name;

    private static HashSet<string> IdsOf(Project project) =>
        ProjectDiagnostics.Descriptors(project).Select(static descriptor => descriptor.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static string? Reason(string id, DiagnosticDescriptor[] descriptors) => descriptors switch
    {
        [] => "is declared by no analyzer this project references, so it was not judged",
        _ when descriptors.All(static descriptor => descriptor.CustomTags.Contains(WellKnownDiagnosticTags.CompilationEnd, StringComparer.Ordinal)) =>
            "is reported only when a whole compilation ends, so an edit cannot judge it - analyze ids=" + id + " does",
        _ => null,
    };
}
