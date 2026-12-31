using System.Collections.Concurrent;

namespace TerseSharp.Core;

internal sealed class TextPool
{
    private readonly ConcurrentDictionary<string, string> held;
    private readonly ConcurrentDictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> spans;

    public TextPool()
    {
        held = new(StringComparer.Ordinal);
        spans = held.GetAlternateLookup<ReadOnlySpan<char>>();
    }

    public string Shared(ReadOnlySpan<char> text) => spans.TryGetValue(text, out var known) ? known : Shared(text.ToString());

    private string Shared(string text) => held.GetOrAdd(text, text);
}
