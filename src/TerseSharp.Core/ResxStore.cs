using System.Collections.Concurrent;

namespace TerseSharp.Core;

internal sealed class ResxStore
{
    private readonly ConcurrentDictionary<string, ResxFacts> families = new(PathBoundary.Comparer);

    private Tally? named;

    public ResxEntryCache Entries { get; } = new();

    public int Names(ResxEntries[] read)
    {
        if (named is { } known && known.Read.AsSpan().SequenceEqual(read))
            return known.Names;

        var names = read.SelectMany(static file => file.All).Select(static entry => entry.Name).ToHashSet(StringComparer.Ordinal).Count;

        named = new(read, names);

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

    private ResxFacts Known(ResxFamily family, ResxEntries[] read) =>
        families.TryGetValue(family.Neutral.Path, out var known) && known.IsOf(family, read)
            ? known
            : families[family.Neutral.Path] = new(family, read);

    private sealed record Tally(ResxEntries[] Read, int Names);
}
