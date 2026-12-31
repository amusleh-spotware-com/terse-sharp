using System.Buffers;
using System.Text.RegularExpressions;

namespace TerseSharp.Core;

internal static partial class ComposedLookup
{
    private const string Call = "GetString";
    private const string Indexer = "ocalizer";

    private static readonly SearchValues<string> Openers = SearchValues.Create([Call, Indexer], StringComparison.Ordinal);

    public static SearchNeed Need { get; } = SearchNeed.Of([Call, Indexer], regex: false);

    public static bool MayBeIn(ReadOnlySpan<byte> content) => content.IndexOf("GetString"u8) >= 0 || content.IndexOf("ocalizer"u8) >= 0;

    public static int CountIn(ReadOnlySpan<char> text)
    {
        var line = new TextLine(text);
        var composed = 0;

        for (var next = text.IndexOfAny(Openers); next >= 0; next = line.After(Openers))
        {
            line.MoveTo(next);
            composed += Composed().IsMatch(line.Text) ? 1 : 0;
        }

        return composed;
    }

    [GeneratedRegex(@"(GetString\s*\(\s*[^""\s)]|GetString\s*\([^)]*\+|ocalizer\s*\[\s*[^""\]]|ocalizer\s*\[[^\]]*\+)", RegexOptions.None, 2000)]
    private static partial Regex Composed();
}
