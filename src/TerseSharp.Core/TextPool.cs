using System.Collections.Concurrent;

namespace TerseSharp.Core;

internal sealed class TextPool
{
    private const int MaxCharacters = 8 * 1024 * 1024;

    private readonly ConcurrentDictionary<string, string> held;
    private readonly ConcurrentDictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> spans;

    private long characters;

    public TextPool()
    {
        held = new(StringComparer.Ordinal);
        spans = held.GetAlternateLookup<ReadOnlySpan<char>>();
    }

    public string Shared(ReadOnlySpan<char> text) => spans.TryGetValue(text, out var known) ? known : Shared(text.ToString());

    private string Shared(string text)
    {
        if (Interlocked.Add(ref characters, text.Length) > MaxCharacters)
        {
            held.Clear();
            Interlocked.Exchange(ref characters, text.Length);
        }

        return held.GetOrAdd(text, text);
    }
}
