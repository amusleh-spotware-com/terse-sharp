using System.Collections.Immutable;
using System.Text;

namespace TerseSharp.Core;

internal readonly struct LiteralRun(int capacity)
{
    private const int MinLength = 2;

    private readonly StringBuilder text = new(capacity);

    public void Add(char literal) => text.Append(literal);

    public ImmutableArray<ImmutableArray<string>> Closed(ImmutableArray<ImmutableArray<string>> needed)
    {
        var literal = text.ToString();

        text.Clear();

        return literal.Length < MinLength ? needed : [.. needed.Select(alternative => alternative.Add(literal))];
    }
}
