namespace TerseSharp.Core;

internal readonly record struct ResxAligned(ResxEntry?[] Entries, int Matched, ResxEntry[] Strays)
{
    public int Distinct => Matched + (Strays is [] ? 0 : Strays.Select(static entry => entry.Name).Distinct(StringComparer.Ordinal).Count());
}

internal sealed class ResxKeys
{
    private readonly Dictionary<string, int> positions;

    public ResxKeys(ResxEntries neutral)
    {
        positions = [with(neutral.Translatable.Length, StringComparer.Ordinal)];

        foreach (var entry in neutral.Translatable)
            positions.TryAdd(entry.Name, positions.Count);
    }

    public int Count => positions.Count;

    public int this[string name] => positions[name];

    public ResxAligned Aligned(ResxEntries culture)
    {
        var entries = new ResxEntry?[Count];
        var matched = 0;
        List<ResxEntry> strays = [];

        foreach (var entry in culture.Translatable)
        {
            if (!positions.TryGetValue(entry.Name, out var position))
            {
                strays.Add(entry);

                continue;
            }

            matched += entries[position] is null ? 1 : 0;
            entries[position] ??= entry;
        }

        return new(entries, matched, [.. strays]);
    }
}
