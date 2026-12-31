using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

internal sealed record AddedSource(DocumentInfo Info, string Path, string Folder, SourceText Text)
{
    public static AddedSource? From(Document? document) =>
        document is { FilePath: { Length: > 0 } path } && System.IO.Path.GetDirectoryName(path) is { Length: > 0 } folder && document.TryGetText(out var text)
            ? new(DocumentInfo.Create(document.Id, document.Name, document.Folders, document.SourceCodeKind, TextLoader.From(TextAndVersion.Create(text, VersionStamp.Create(), path)), path), path, folder, text)
            : null;

    public void Write()
    {
        Directory.CreateDirectory(Folder);

        using var writer = new StreamWriter(Path, append: false, Text.Encoding ?? Encoding.UTF8);

        Text.Write(writer);
    }
}
