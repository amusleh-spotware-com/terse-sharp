namespace TerseSharp.Core;

public readonly record struct StatusProbe(bool Conclusive, bool Tracked, bool Untracked)
{
    public static StatusProbe Inconclusive { get; } = new(false, true, true);

    public static StatusProbe Parse(ReadOnlySpan<char> porcelain)
    {
        var probe = new StatusProbe(true, false, false);
        var renamed = false;

        foreach (var range in porcelain.Split('\0'))
        {
            (probe, renamed) = renamed ? (probe, false) : Read(probe, porcelain[range]);

            if (!probe.Conclusive)
                return Inconclusive;
        }

        return probe;
    }

    private static (StatusProbe Probe, bool Renamed) Read(StatusProbe probe, ReadOnlySpan<char> entry) => entry switch
    {
        "# branch.oid (initial)" => (Inconclusive, false),
        ['2', ' ', ..] => (probe with { Tracked = true }, true),
        ['1' or 'u', ' ', ..] => (probe with { Tracked = true }, false),
        ['?', ' ', ..] => (probe with { Untracked = true }, false),
        _ => (probe, false),
    };
}
