using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

internal static class HunkSpan
{
    public static TextSpan? Covering(SourceText text, DiffHunk hunk)
    {
        if (text.Lines.Count is 0)
            return null;

        var start = Math.Clamp(hunk.Start, 1, text.Lines.Count);

        if (hunk.Count is 0)
            return new TextSpan(text.Lines[start - 1].Start, 0);

        var first = text.Lines[start - 1];
        var last = text.Lines[Math.Clamp(hunk.End, start, text.Lines.Count) - 1];

        return TextSpan.FromBounds(first.Start, last.End);
    }
}
