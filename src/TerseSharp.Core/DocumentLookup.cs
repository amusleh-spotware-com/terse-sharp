using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public static class DocumentLookup
{
    public static Document? Find(LoadedWorkspace workspace, string path)
    {
        var full = Path.IsPathRooted(path)
            ? Path.GetFullPath(path)
            : Path.GetFullPath(Path.Combine(workspace.Root, path));
        var name = Path.GetFileName(full);

        if (Indexed(workspace.Solution, full, name) is { } indexed)
            return indexed;

        return workspace.Solution.Projects
            .SelectMany(project => project.Documents)
            .FirstOrDefault(document => Matches(document, full, name));
    }

    private static Document? Indexed(Solution solution, string full, string name)
    {
        Document[] named = [.. solution.GetDocumentIdsWithFilePath(full).Select(solution.GetDocument).OfType<Document>().Where(document => Matches(document, full, name))];

        return named is [] or [_]
            ? named.FirstOrDefault()
            : solution.ProjectIds.Select(project => Array.Find(named, document => document.Project.Id == project)).FirstOrDefault(static document => document is not null);
    }

    private static bool Matches(Document document, string full, string name) =>
        string.Equals(document.Name, name, PathBoundary.Comparison)
        && PathBoundary.SameFile(document.FilePath, full);
}
