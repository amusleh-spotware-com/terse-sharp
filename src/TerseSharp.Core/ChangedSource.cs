using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

internal sealed record ChangedSource(DocumentId Id, string Path, SourceText Text, SourceText? Before)
{
    private static readonly UTF8Encoding Plain = new(encoderShouldEmitUTF8Identifier: false);

    public Encoding Encoding => Text.Encoding ?? Before?.Encoding ?? Plain;

    public bool IsSame => Before is not null && Before.ContentEquals(Text) && FileEncoding.Same(Before.Encoding, Text.Encoding);

    public static ChangedSource? Between(Document? before, Document? after) =>
        after is { FilePath: { Length: > 0 } path } && Held(after) is { } text ? new(after.Id, path, text, Held(before)) : null;

    public void PutBackIn(ReservedFiles files)
    {
        if (Before is not null && files.StampOf(Path) is not null)
            files.Write(Path, Before, Encoding);
    }

    public bool IsOvertakenIn(Solution current) =>
        Before is null || Held(current.GetDocument(Id)) is not { } now || !now.ContentEquals(Before);

    private static SourceText? Held(Document? document) => document is not null && document.TryGetText(out var text) ? text : null;
}
