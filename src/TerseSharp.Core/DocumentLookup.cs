using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public static class DocumentLookup
{
    public static Document? Find(LoadedWorkspace workspace, string path) => Find(workspace.Solution, PathGuard.Full(workspace.Root, path));

    internal static Document? Find(Solution solution, string full)
    {
        var name = Path.GetFileName(full);

        return Listed(solution, full, name) ?? solution.Projects
            .SelectMany(project => project.Documents)
            .FirstOrDefault(document => Matches(document, full, name));
    }

    private static Document? Listed(Solution solution, string full, string name)
    {
        Document[] found = [.. solution.GetDocumentIdsWithFilePath(full).Select(solution.GetDocument).OfType<Document>().Where(document => Matches(document, full, name))];

        return found is [] or [_] ? found.FirstOrDefault() : found.MinBy(document => Place(solution, document));
    }

    private static (int Project, int Document) Place(Solution solution, Document document) =>
        (IndexOf(solution.ProjectIds, document.Project.Id), IndexOf(document.Project.DocumentIds, document.Id));

    private static int IndexOf<TId>(IReadOnlyList<TId> ids, TId asked)
        where TId : class
    {
        for (var index = 0; index < ids.Count; index++)
        {
            if (ids[index].Equals(asked))
                return index;
        }

        return -1;
    }

    private static bool Matches(Document document, string full, string name) =>
        string.Equals(document.Name, name, PathBoundary.Comparison)
        && PathBoundary.SameFile(document.FilePath, full);
}
