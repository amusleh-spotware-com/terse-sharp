using System.Collections.Concurrent;

namespace TerseSharp.Core;

internal sealed class WordTable
{
    private const int Expected = 1 << 16;
    private const int MaxPatterns = 64;
    private readonly ConcurrentDictionary<string, int> ids = new(Environment.ProcessorCount, Expected, StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, int>.AlternateLookup<ReadOnlySpan<char>> spans;
    private readonly ConcurrentDictionary<string, WordSet> patterns = new(StringComparer.Ordinal);
    private readonly Lock growth = new();
    private Slots slots = new(new string[Expected], new ulong[Expected], 0);

    public WordTable() => spans = ids.GetAlternateLookup<ReadOnlySpan<char>>();

    public int Count => Volatile.Read(ref slots).Count;

    public string this[int id] => Volatile.Read(ref slots).Words[id];

    public int Id(ReadOnlySpan<char> word) => spans.TryGetValue(word, out var known) ? known : Added(word);

    public int Find(ReadOnlySpan<char> word) => spans.TryGetValue(word, out var known) ? known : -1;

    public WordSet Matching(NamePattern pattern)
    {
        var held = Volatile.Read(ref slots);
        var known = patterns.GetValueOrDefault(pattern.Text, WordSet.Empty);

        if (known.Known == held.Count)
            return known;

        if (patterns.Count >= MaxPatterns)
            patterns.Clear();

        return patterns[pattern.Text] = new WordSet([.. known.Ids, .. Matching(pattern, held, known.Known)], held.Count);
    }

    private static List<int> Matching(NamePattern pattern, Slots held, int from)
    {
        List<int> matched = [];

        for (var id = from; id < held.Count; id++)
        {
            if (DeclaredNameMask.Covers(held.Masks[id], pattern.Mask) && pattern.Matches(held.Words[id]))
                matched.Add(id);
        }

        return matched;
    }

    public WordSet Named(params ReadOnlySpan<string> words)
    {
        List<int> found = [with(words.Length)];

        foreach (var word in words)
        {
            if (Find(word) is var id and >= 0)
                found.Add(id);
        }

        return new WordSet([.. found], Count);
    }

    public WordSet Containing(string[] parts)
    {
        var held = Volatile.Read(ref slots);
        var masks = Array.ConvertAll(parts, static part => DeclaredNameMask.Pattern(part));
        List<int> matched = [];

        for (var id = 0; id < held.Count; id++)
        {
            if (HoldsOne(held.Words[id], held.Masks[id], parts, masks))
                matched.Add(id);
        }

        return new WordSet([.. matched], held.Count);
    }

    private static bool HoldsOne(string word, ulong mask, string[] parts, ulong[] masks)
    {
        for (var index = 0; index < parts.Length; index++)
        {
            if (DeclaredNameMask.Covers(mask, masks[index]) && word.Contains(parts[index], StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private int Added(ReadOnlySpan<char> word)
    {
        lock (growth)
        {
            if (spans.TryGetValue(word, out var known))
                return known;

            var held = slots.Roomy();
            var name = word.ToString();
            var id = held.Count;

            held.Words[id] = name;
            held.Masks[id] = DeclaredNameMask.OfName(name);
            Volatile.Write(ref slots, held with { Count = id + 1 });

            return ids[name] = id;
        }
    }

    private sealed record Slots(string[] Words, ulong[] Masks, int Count)
    {
        public Slots Roomy()
        {
            if (Count < Words.Length)
                return this;

            var words = Words;
            var masks = Masks;

            Array.Resize(ref words, Count * 2);
            Array.Resize(ref masks, Count * 2);

            return new(words, masks, Count);
        }
    }
}
