using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed record RazorRoute(string Template, string Relative, Project? Project);

internal static class RazorRouteClashes
{
    public static IEnumerable<RazorFinding> Judge(IEnumerable<RazorRoute> routes, Solution solution)
    {
        var applications = new Lazy<HashSet<string>[]>(() => [.. solution.Projects.Where(IsHost).Select(FilesOf)]);

        return routes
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

    private static bool IsHost(Project project) =>
        project.AdditionalDocuments.Any(static document => document.FilePath is { } path && RazorDocument.IsRazor(path)) && !TestScope.IsTest(project);

    private static HashSet<string> FilesOf(Project project) =>
    [
        with(StringComparer.FromComparison(PathBoundary.Comparison)),
        .. project.Solution.GetProjectDependencyGraph()
            .GetProjectsThatThisProjectTransitivelyDependsOn(project.Id)
            .Append(project.Id)
            .Select(id => project.Solution.GetProject(id)?.FilePath)
            .OfType<string>(),
    ];
}
