using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed record RazorRoute(string Template, string Relative, Project? Project);

internal static class RazorRouteClashes
{
    public static IEnumerable<RazorFinding> Judge(IEnumerable<RazorRoute> routes, Solution solution)
    {
        var applications = new Lazy<HashSet<string>[]>(() => [.. solution.Projects.Where(IsHost).Select(FilesOf)]);

        return routes
            .OrderBy(static route => route.Relative, StringComparer.Ordinal)
            .GroupBy(static route => route.Template, StringComparer.OrdinalIgnoreCase)
            .SelectMany(group => Clashes([.. group], applications));
    }

    private static IEnumerable<RazorFinding> Clashes(RazorRoute[] routes, Lazy<HashSet<string>[]> applications)
    {
        for (var index = 1; index < routes.Length; index++)
        {
            var route = routes[index];

            if (routes.Take(index).FirstOrDefault(earlier => AreInOneApplication(earlier.Project, route.Project, applications)) is { } first)
                yield return Clash(route, first);
        }
    }

    private static RazorFinding Clash(RazorRoute route, RazorRoute first) => new(
        "RZR006",
        route.Relative,
        1,
        route.Template,
        "DUPLICATE_ROUTE",
        "also declared by " + first.Relative + " - AmbiguousMatchException on navigation");

    private static bool AreInOneApplication(Project? first, Project? second, Lazy<HashSet<string>[]> applications) =>
        (first?.FilePath, second?.FilePath) is ({ } one, { } other)
        && (string.Equals(one, other, PathBoundary.Comparison) || applications.Value.Any(files => files.IsSupersetOf([one, other])));

    private static bool IsHost(Project project) => (HoldsRazor(project) || IsRunnable(project)) && !TestScope.IsTest(project);

    private static bool HoldsRazor(Project project) =>
        project.AdditionalDocuments.Any(static document => document.FilePath is { } path && RazorDocument.IsRazor(path));

    private static bool IsRunnable(Project project) =>
        project.CompilationOptions?.OutputKind is OutputKind.ConsoleApplication or OutputKind.WindowsApplication;

    private static HashSet<string> FilesOf(Project project) =>
    [
        with(StringComparer.FromComparison(PathBoundary.Comparison)),
        .. (HoldsRazor(project) ? Everything(project) : Libraries(project)).Append(project).Select(static reached => reached.FilePath).OfType<string>(),
    ];

    private static IEnumerable<Project> Everything(Project project) => project.Solution
        .GetProjectDependencyGraph()
        .GetProjectsThatThisProjectTransitivelyDependsOn(project.Id)
        .Select(project.Solution.GetProject)
        .OfType<Project>();

    private static IEnumerable<Project> Libraries(Project host)
    {
        Project[] reached = [.. Everything(host)];
        Project[] applications = [.. reached.Where(IsRunnable)];

        return reached.Except([.. applications, .. applications.SelectMany(Everything)]);
    }
}
