using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static partial class AddedCoverage
{
    private static readonly char[] Wildcards = ['*', '?'];

    public static async Task<bool> IsCompleteAsync(Solution after, ProjectId projectId, IReadOnlyList<string> files, CancellationToken cancellationToken)
    {
        if (after.GetProject(projectId) is not { FilePath: { Length: > 0 } projectPath } || Path.GetDirectoryName(projectPath) is not { } directory)
            return false;

        foreach (var project in after.Projects)
        {
            var twin = PathBoundary.Comparer.Equals(project.FilePath, projectPath);
            var complete = twin ? Holds(project, files) : !Reaches(project, directory) && !await GlobsAsync(project, files, cancellationToken).ConfigureAwait(false);

            if (!complete)
                return false;
        }

        return true;
    }

    private static bool Holds(Project project, IReadOnlyList<string> files) =>
        files.All(file => project.Solution.GetDocumentIdsWithFilePath(file).Any(document => document.ProjectId == project.Id));

    private static bool Reaches(Project project, string directory)
    {
        var own = Path.GetDirectoryName(project.FilePath) is { } folder && !PathBoundary.Comparer.Equals(folder, directory) && PathBoundary.Contains(directory, folder) ? folder : null;

        return project.Documents.Any(document => document.FilePath is { } path
            && PathBoundary.Contains(directory, path)
            && (own is null || !PathBoundary.Contains(own, path)));
    }

    private static async Task<bool> GlobsAsync(Project project, IReadOnlyList<string> files, CancellationToken cancellationToken)
    {
        if (Path.GetDirectoryName(project.FilePath) is not { } directory || !File.Exists(project.FilePath))
            return false;

        var text = await File.ReadAllTextAsync(project.FilePath, cancellationToken).ConfigureAwait(false);

        return CompileInclude().Matches(text)
            .SelectMany(match => match.Groups["items"].Value.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .Where(item => item.IndexOfAny(Wildcards) >= 0)
            .Any(item => MayReach(directory, item, files));
    }

    private static bool MayReach(string directory, string item, IReadOnlyList<string> files)
    {
        var literal = item[..item.IndexOfAny(Wildcards)].Replace('\\', '/');
        var root = Path.GetFullPath(literal[..(literal.LastIndexOf('/') + 1)], directory);

        return item.Contains("$(", StringComparison.Ordinal) || files.Any(file => PathBoundary.Contains(root, file));
    }

    [GeneratedRegex("<Compile\\s[^>]*?Include\\s*=\\s*[\"'](?<items>[^\"']*)[\"']", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CompileInclude();
}
