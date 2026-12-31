using System.Runtime.CompilerServices;

namespace TerseSharp.Core;

internal sealed class ResxStore
{
    private readonly ConditionalWeakTable<ResxEntries, ResxFacts> families = [];

    private Tally? named;

    public ResxEntryCache Entries { get; } = new();

    public int Names(ResxEntries[] read)
    {
        if (named is { } known && known.IsOf(read))
            return known.Names;

        var names = read.SelectMany(static file => file.All).Select(static entry => entry.Name).ToHashSet(StringComparer.Ordinal).Count;

        named = new(Array.ConvertAll(read, static file => new WeakReference<ResxEntries>(file)), names);

        return names;
    }

    public ResxFacts Facts(ResxFamily family) => Facts([family])[0];

    public ResxFacts[] Facts(ResxFamily[] asked)
    {
        var read = Entries.Of([.. asked.SelectMany(static family => family.Files).Select(static file => file.Path)]);
        var facts = new ResxFacts[asked.Length];
        var from = 0;

        for (var index = 0; index < asked.Length; index++)
        {
            var files = 1 + asked[index].Cultures.Count;

            facts[index] = Known(asked[index], read[from..(from + files)]);
            from += files;
        }

        return facts;
    }

    private ResxFacts Known(ResxFamily family, ResxEntries[] read)
    {
        if (families.TryGetValue(read[0], out var known) && known.IsOf(family, read))
            return known;

        var facts = new ResxFacts(family, read);

        families.AddOrUpdate(read[0], facts);

        return facts;
    }

    private sealed record Tally(WeakReference<ResxEntries>[] Read, int Names)
    {
        public bool IsOf(ResxEntries[] read) =>
            Read.Length == read.Length && Read.Zip(read).All(static pair => pair.First.TryGetTarget(out var held) && ReferenceEquals(held, pair.Second));
    }
}
