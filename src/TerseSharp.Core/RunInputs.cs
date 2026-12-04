using System.Collections.Frozen;
using Microsoft.Build.Evaluation;
using Microsoft.Build.Exceptions;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public static class RunInputs
{
    private static readonly Dictionary<string, string> WithoutGlobs = new() { ["EnableDefaultItems"] = "false" };

    public static FrozenSet<string> Outside(Solution solution, IReadOnlyCollection<string> roots, IReadOnlyList<string> written)
    {
        var built = Referenced(solution, roots);
        var candidates = built.Count is 0 ? [] : CompiledElsewhere(solution, built, written);

        return candidates.Length is not 0 && Evaluated(built) is { } reached
            ? CompiledElsewhere(solution, reached, candidates).ToFrozenSet(StringComparer.OrdinalIgnoreCase)
            : FrozenSet<string>.Empty;
    }

    private static HashSet<string> Referenced(Solution solution, IReadOnlyCollection<string> roots)
    {
        var graph = solution.GetProjectDependencyGraph();
        var built = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var root in roots)
        {
            var targets = Targets(solution, root);

            if (targets.Length is 0)
                return [];

            built.UnionWith(Paths(solution, targets.SelectMany(graph.GetProjectsThatThisProjectTransitivelyDependsOn).Concat(targets)));
        }

        return built;
    }

    private static ProjectId[] Targets(Solution solution, string root) =>
    [
        .. solution.Projects
            .Where(project => string.Equals(project.FilePath, root, StringComparison.OrdinalIgnoreCase))
            .Select(project => project.Id),
    ];

    private static IEnumerable<string> Paths(Solution solution, IEnumerable<ProjectId> projects) =>
        projects.Select(id => solution.GetProject(id)?.FilePath).OfType<string>();

    private static string[] CompiledElsewhere(Solution solution, HashSet<string> built, IReadOnlyList<string> written) =>
        [.. written.Where(path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) && IsCompiledElsewhere(solution, built, path))];

    private static bool IsCompiledElsewhere(Solution solution, HashSet<string> built, string path)
    {
        var documents = solution.GetDocumentIdsWithFilePath(path);

        return documents.Length is not 0
            && documents.All(id => solution.GetProject(id.ProjectId)?.FilePath is { } project && !built.Contains(project));
    }

    private static HashSet<string>? Evaluated(HashSet<string> built)
    {
        try
        {
            lock (ProjectGlobs.EvaluationGate)
            {
                using var collection = new ProjectCollection(WithoutGlobs);

                return Reached(collection, built);
            }
        }
        catch (Exception exception) when (exception is InvalidProjectFileException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static HashSet<string> Reached(ProjectCollection collection, HashSet<string> built)
    {
        var reached = new HashSet<string>(built, StringComparer.OrdinalIgnoreCase);
        var pending = new Queue<string>(built);

        while (pending.TryDequeue(out var path))
        {
            foreach (var reference in References(collection, path).Where(reached.Add))
                pending.Enqueue(reference);
        }

        return reached;
    }

    private static IEnumerable<string> References(ProjectCollection collection, string path) => collection
        .LoadProject(path)
        .ItemsIgnoringCondition
        .Where(item => item.ItemType is "ProjectReference")
        .Select(item => item.GetMetadataValue("FullPath"))
        .Where(File.Exists);
}
