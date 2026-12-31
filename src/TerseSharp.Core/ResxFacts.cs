namespace TerseSharp.Core;

internal sealed class ResxFacts(ResxFamily family, ResxEntries[] files)
{
    private Counts? counts;
    private Checked? validated;

    public ResxFamily Family => family;

    public ResxEntries Neutral => files[0];

    public int NeutralCount => Counted().Neutral;

    public IReadOnlyList<int> CultureCounts => Counted().Cultures;

    public int Missing => family.Kind is ResxKind.WinForms ? 0 : Counted().Missing;

    public bool IsOf(ResxFamily asked, ResxEntries[] read) =>
        files.AsSpan().SequenceEqual(read) && string.Equals(family.Designer, asked.Designer, StringComparison.Ordinal);

    public ResxFinding[] Findings()
    {
        var designer = ResxDesignerText.PathOf(family) is { } path ? FileProof.Settled(path) : default;

        if (validated is { } known && designer.IsProven && known.Designer == designer)
            return known.Findings;

        var found = ResxFindings.Of(family, files);

        validated = new(designer, found);

        return found;
    }

    private Counts Counted()
    {
        if (counts is { } known)
            return known;

        var keys = new ResxKeys(files[0]);
        var aligned = Array.ConvertAll(files[1..], keys.Aligned);

        return counts = new(keys.Count, Array.ConvertAll(aligned, static culture => culture.Distinct), aligned.Sum(culture => keys.Count - culture.Matched));
    }

    private sealed record Counts(int Neutral, int[] Cultures, int Missing);

    private sealed record Checked(FileProof Designer, ResxFinding[] Findings);
}
