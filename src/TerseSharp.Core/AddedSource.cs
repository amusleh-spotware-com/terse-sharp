using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

internal sealed record AddedSource(DocumentInfo Info, string Path, string Folder, SourceText Text)
{
    public static AddedSource? From(Document? document) =>
        document is { FilePath: { Length: > 0 } path } && System.IO.Path.GetDirectoryName(path) is { Length: > 0 } folder && IsInItsProject(document, path) && document.TryGetText(out var text)
            ? new(DocumentInfo.Create(document.Id, document.Name, document.Folders, document.SourceCodeKind, TextLoader.From(TextAndVersion.Create(text, VersionStamp.Create(), path)), path), path, folder, text)
            : null;

    private static bool IsInItsProject(Document document, string path) =>
        System.IO.Path.GetDirectoryName(document.Project.FilePath) is { Length: > 0 } project && PathBoundary.Contains(project, path);
}
