using System.Text;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class EncodingGate
{
    public static async Task<TerseError?> RefusalAsync(SolutionChange change, CancellationToken cancellationToken)
    {
        foreach (var id in change.Changed)
        {
            if (change.Before.GetDocument(id) is null || change.After.GetDocument(id) is not { FilePath: { } path } document)
                continue;

            if (await UnheldAsync(document, path, cancellationToken).ConfigureAwait(false) is { } encoding)
                return Refusal(PositionFormat.Relative(change.Root, path), encoding);
        }

        return null;
    }

    public static async Task<TerseError?> RefusalAsync(IEnumerable<EncodedWrite> writes, CancellationToken cancellationToken)
    {
        foreach (var write in writes)
        {
            var encoding = await EncodedFile.EncodingAsync(write.Path, cancellationToken).ConfigureAwait(false);

            if (!FileEncoding.IsUnicode(encoding) && !FileEncoding.Holds(encoding, write.Text))
                return Refusal(write.Relative, encoding);
        }

        return null;
    }

    public static TerseError Refusal(string path, Encoding encoding) => Errors.Invalid(
        string.Create(CultureInfo.InvariantCulture, $"'{path}' is saved as {encoding.WebName} and the new text holds a character that encoding cannot store, so nothing was written"),
        string.Create(CultureInfo.InvariantCulture, $"use only characters {encoding.WebName} has - a C# escape such as \\u2192 always works in a string - or save the file as UTF-8 first, then repeat the call"));

    private static async Task<Encoding?> UnheldAsync(Document document, string path, CancellationToken cancellationToken)
    {
        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        var disk = await EncodedFile.EncodingAsync(path, cancellationToken).ConfigureAwait(false);
        var encoding = text.Encoding is { } held && !FileEncoding.IsUnicode(held) ? held : disk;

        return FileEncoding.IsUnicode(encoding) || FileEncoding.Holds(encoding, text.ToString()) ? null : encoding;
    }
}
