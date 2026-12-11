using System.Buffers;
using System.Runtime.InteropServices;

namespace TerseSharp.Core;

public sealed class RepeatedLineFold
{
    private const int MinFoldedLength = 60;

    private static readonly SearchValues<string> ComparedValues = SearchValues.Create(["Expected", "Actual", "But was"], StringComparison.Ordinal);

    private readonly Dictionary<string, int> printed = [with(StringComparer.Ordinal)];

    public IEnumerable<string> Fold(IEnumerable<string> lines, int ordinal)
    {
        var (folded, source) = (0, 0);
        foreach (var line in lines)
        {
            var first = FirstPrinted(line, ordinal);
            if ((first is 0 || first != source) && Marker(folded, source) is { } marker)
                yield return marker;

            if (first is 0)
                yield return line;

            (folded, source) = first is 0 ? (0, 0) : (first == source ? folded + 1 : 1, first);
        }

        if (Marker(folded, source) is { } last)
            yield return last;
    }

    private int FirstPrinted(string line, int ordinal)
    {
        if (line.Length < MinFoldedLength || line.AsSpan().ContainsAny(ComparedValues))
            return 0;

        ref var first = ref CollectionsMarshal.GetValueRefOrAddDefault(printed, line, out var exists);
        if (!exists)
            first = ordinal;

        return first == ordinal ? 0 : first;
    }

    private static string? Marker(int folded, int source) => folded switch
    {
        0 => null,
        1 => string.Create(CultureInfo.InvariantCulture, $"(same as failure #{source})"),
        _ => string.Create(CultureInfo.InvariantCulture, $"({folded} lines same as failure #{source})"),
    };
}
