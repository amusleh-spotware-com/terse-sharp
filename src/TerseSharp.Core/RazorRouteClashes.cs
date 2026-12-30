using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed record RazorRoute(string Template, string Relative, Project? Project);

internal static class RazorRouteClashes
{
    public static async Task<IReadOnlyList<RazorFinding>> JudgeAsync(IEnumerable<RazorRoute> routes, Solution solution, CancellationToken cancellationToken)
    {
        var shared = routes
            .Where(static route => route.Template is ['/', ..] or ['~', '/', ..])
            .OrderBy(static route => route.Relative, StringComparer.Ordinal)
            .GroupBy(static route => route.Template, StringComparer.OrdinalIgnoreCase)
            .Select(static group => group.ToArray())
            .Where(static group => group.Length > 1)
            .ToArray();

        if (shared.Length is 0)
            return [];

        var applications = await RazorApplications.OfAsync(solution, cancellationToken).ConfigureAwait(false);

        return [.. shared.SelectMany(group => Clashes(group, applications))];
    }

    private static IEnumerable<RazorFinding> Clashes(RazorRoute[] routes, HashSet<string>[] applications)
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

    private static bool AreInOneApplication(Project? first, Project? second, HashSet<string>[] applications) =>
        (first?.FilePath, second?.FilePath) is ({ } one, { } other)
        && (string.Equals(one, other, PathBoundary.Comparison) || applications.Any(files => files.IsSupersetOf([one, other])));
}
