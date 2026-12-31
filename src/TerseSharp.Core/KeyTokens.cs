using System.Buffers;

namespace TerseSharp.Core;

internal sealed class KeyTokens
{
    private static readonly SearchValues<char> Starts = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZ_abcdefghijklmnopqrstuvwxyz");
    private static readonly SearchValues<char> Parts = SearchValues.Create("0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ_abcdefghijklmnopqrstuvwxyz");

    private readonly string[] names;
    private readonly bool[] seen;
    private readonly Dictionary<string, int>.AlternateLookup<ReadOnlySpan<char>> positions;

    private KeyTokens(IEnumerable<string> wanted)
    {
        names = [.. wanted.Distinct(StringComparer.Ordinal)];
        seen = new bool[names.Length];
        positions = Enumerable.Range(0, names.Length).ToDictionary(index => names[index], StringComparer.Ordinal).GetAlternateLookup<ReadOnlySpan<char>>();
    }

    public static async Task<HashSet<string>> UnseenAsync(PathIndex index, IEnumerable<string> names, CancellationToken cancellationToken)
    {
        var tokens = new KeyTokens(names);
        var files = PathSweep.Over(index, static (in path) => ResxUsageService.IsScannable(path.FullPath.AsSpan()), cancellationToken);

        await Parallel.ForEachAsync(files, ParallelWork.Options(cancellationToken), tokens.ReadAsync).ConfigureAwait(false);

        return [with(StringComparer.Ordinal), .. tokens.Unseen()];
    }

    public static string[] UnseenIn(ReadOnlySpan<char> text, IEnumerable<string> names)
    {
        var tokens = new KeyTokens(names);

        tokens.Mark(text);

        return [.. tokens.Unseen()];
    }

    private IEnumerable<string> Unseen() => names.Where((_, at) => !seen[at]);

    private async ValueTask ReadAsync(WorkspacePath path, CancellationToken cancellationToken)
    {
        try
        {
            using var content = await PooledBytes.ReadAsync(path.FullPath, cancellationToken).ConfigureAwait(false);
            using var text = DecodedText.AsRead(content.Span);

            Mark(text.Span);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private void Mark(ReadOnlySpan<char> text)
    {
        for (var rest = text; rest.IndexOfAny(Starts) is var at and >= 0;)
        {
            var dotted = Dotted(rest[at..]);

            Seen(dotted);
            rest = rest[(at + dotted.Length)..];
        }
    }

    private void Seen(ReadOnlySpan<char> dotted)
    {
        Named(dotted);

        foreach (var part in dotted.Split('.'))
            Named(dotted[part]);
    }

    private void Named(ReadOnlySpan<char> word)
    {
        if (positions.TryGetValue(word, out var position))
            seen[position] = true;
    }

    private static ReadOnlySpan<char> Dotted(ReadOnlySpan<char> text)
    {
        var end = WordEnd(text, 0);

        while (end + 1 < text.Length && text[end] is '.' && Starts.Contains(text[end + 1]))
            end = WordEnd(text, end + 1);

        return text[..end];
    }

    private static int WordEnd(ReadOnlySpan<char> text, int from) =>
        text[from..].IndexOfAnyExcept(Parts) is var length and >= 0 ? from + length : text.Length;
}
