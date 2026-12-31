using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class RazorApplications
{
    public static async Task<HashSet<string>[]> OfAsync(Solution solution, CancellationToken cancellationToken)
    {
        List<HashSet<string>> applications = [];

        foreach (var host in solution.Projects.Where(IsHost))
            applications.Add(FilesOf(host, HoldsRazor(host) ? Everything(host) : await LibrariesAsync(host, cancellationToken).ConfigureAwait(false)));

        return [.. applications];
    }

    private static bool IsHost(Project project) => (HoldsRazor(project) || IsRunnable(project)) && !TestScope.IsTest(project);

    internal static bool HoldsRazor(Project project) =>
        project.AdditionalDocuments.Any(static document => document.FilePath is { } path && RazorDocument.IsRazor(path));

    private static bool IsRunnable(Project project) =>
        project.CompilationOptions?.OutputKind is OutputKind.ConsoleApplication or OutputKind.WindowsApplication;

    private static HashSet<string> FilesOf(Project project, IEnumerable<Project> held) =>
    [
        with(PathBoundary.Comparer),
        .. held.Append(project).Select(static reached => reached.FilePath).OfType<string>(),
    ];

    private static IEnumerable<Project> Everything(Project project) => project.Solution
        .GetProjectDependencyGraph()
        .GetProjectsThatThisProjectTransitivelyDependsOn(project.Id)
        .Select(project.Solution.GetProject)
        .OfType<Project>();

    private static async Task<IEnumerable<Project>> LibrariesAsync(Project host, CancellationToken cancellationToken)
    {
        var direct = await RazorHostReferences.OfAsync(host.FilePath, cancellationToken).ConfigureAwait(false);

        return Everything(host)
            .Where(reached => reached.FilePath is { } path && !IsRunnable(reached) && direct.Contains(path, PathBoundary.Comparer))
            .SelectMany(static library => Libraries(library).Append(library))
            .Concat(Libraries(host));
    }

    private static IEnumerable<Project> Libraries(Project host)
    {
        Project[] reached = [.. Everything(host)];
        Project[] applications = [.. reached.Where(IsRunnable)];

        return reached.Except([.. applications, .. applications.SelectMany(Everything)]);
    }
}
