using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal readonly record struct LinkedRead(ProjectLinks Links, bool IsWatched);

internal sealed record LinkedReads(Dictionary<string, LinkedRead> Found, bool IsUnchecked)
{
    public static async Task<LinkedReads> OfAsync(Project[] asked, OmittedScope scope, CancellationToken cancellationToken)
    {
        var axes = scope.Workspace.Load.Axes;
        var written = await WrittenAsync(asked, cancellationToken).ConfigureAwait(false);
        List<Project> open = [.. asked.Where((project, index) => written[index].Open is not [] || ConfigurationBuilds.AreKnown(project, axes))];
        var evaluated = await ConfigurationBuilds.LinkedAsync(open, axes, scope.Budget, cancellationToken).ConfigureAwait(false);

        return new(
            asked.Zip(written).ToDictionary(
                static pair => pair.First.FilePath ?? string.Empty,
                pair => Read(pair.Second, open.IndexOf(pair.First) is var at and >= 0 ? evaluated?[at] : [], scope.Workspace),
                PathBoundary.Comparer),
            evaluated is null);
    }

    private static async Task<LinkedFiles[]> WrittenAsync(Project[] projects, CancellationToken cancellationToken)
    {
        var written = new LinkedFiles[projects.Length];

        await Parallel.ForEachAsync(
            Enumerable.Range(0, projects.Length),
            ParallelWork.Options(cancellationToken),
            async (index, token) => written[index] = await LinkedSources.OfAsync(projects[index].FilePath ?? string.Empty, token).ConfigureAwait(false)).ConfigureAwait(false);

        return written;
    }

    private static LinkedRead Read(LinkedFiles written, string[]? evaluated, LoadedWorkspace workspace) => new(
        new([.. written.Sources, .. evaluated ?? []], written.Unread),
        evaluated is not null && Array.TrueForAll(written.Probed, path => workspace.Contains(path) && !WorkspaceFiles.IsExcluded(path, workspace.Root)));
}
