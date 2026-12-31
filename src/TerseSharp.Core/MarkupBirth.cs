using System.Buffers;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

internal sealed record MarkupBirth(DocumentInfo Page, DocumentInfo Metadata)
{
    private static readonly SearchValues<char> Signs = SearchValues.Create("*?{},;[]#!");

    public static MarkupBirth[] ForFile(Solution solution, string full, SourceText text)
    {
        var nearest = solution.Projects.Where(project => Reaches(project, full)).MaxBy(static project => FolderOf(project).Length);

        return nearest?.FilePath is { } path && ProjectGlobs.IncludesPages(path)
            ? [.. solution.Projects.Where(project => PathBoundary.SameFile(project.FilePath, path) && RazorApplications.HoldsRazor(project)).Select(project => Placed(project, full, text))]
            : [];
    }

    public static Solution Without(Solution held, Solution forked)
    {
        var kept = forked;

        foreach (var change in forked.GetChanges(held).GetProjectChanges())
            kept = kept.RemoveAdditionalDocuments([.. change.GetAddedAdditionalDocuments()]).RemoveAnalyzerConfigDocuments([.. change.GetAddedAnalyzerConfigDocuments()]);

        return kept;
    }

    public Solution AddedTo(Solution solution) => IsHeldIn(solution) ? solution : solution.AddAdditionalDocument(Page).AddAnalyzerConfigDocuments([Metadata]);

    public bool IsHeldIn(Solution solution) =>
        solution.GetProject(Page.Id.ProjectId) is not { } project || project.AdditionalDocuments.Any(document => PathBoundary.SameFile(document.FilePath, Page.FilePath));

    private static MarkupBirth Placed(Project project, string full, SourceText text) => new(
        Described(project, full, text),
        Described(project, full + ".editorconfig", SourceText.From(MetadataOf(FolderOf(project), full), Encoding.UTF8)));

    private static DocumentInfo Described(Project project, string full, SourceText text) => DocumentInfo.Create(
        DocumentId.CreateNewId(project.Id),
        Path.GetFileName(full),
        loader: TextLoader.From(TextAndVersion.Create(text, VersionStamp.Create())),
        filePath: full);

    private static string MetadataOf(string folder, string full)
    {
        var target = Convert.ToBase64String(Encoding.UTF8.GetBytes(Path.GetRelativePath(folder, full)));

        return string.Create(CultureInfo.InvariantCulture, $"is_global = true\n\n[{Escaped(full)}]\nbuild_metadata.AdditionalFiles.TargetPath = {target}\n");
    }

    private static string Escaped(string full)
    {
        var escaped = new StringBuilder(full.Length + 8);

        foreach (var sign in full)
        {
            if (Signs.Contains(sign))
                escaped.Append('\\');

            escaped.Append(sign == Path.DirectorySeparatorChar ? '/' : sign);
        }

        return escaped.ToString();
    }

    private static string FolderOf(Project project) => Path.GetDirectoryName(project.FilePath) ?? string.Empty;

    private static bool Reaches(Project project, string full) =>
        FolderOf(project) is { Length: > 0 } folder && PathBoundary.Contains(folder, full) && !WorkspaceFiles.IsExcluded(full, folder);
}
