namespace TerseSharp.Core;

internal static class AdviceFold
{
    public static IEnumerable<string> Lines(IEnumerable<string> findings) => findings
        .Select(AdvisedFinding.Parsed)
        .GroupBy(static finding => (finding.Head, finding.Advice))
        .SelectMany(static group => Folded([.. group]));

    private static IEnumerable<string> Folded(AdvisedFinding[] findings) => findings is [var only]
        ? [only.Text]
        : findings.Select(static finding => "  " + finding.Place).Prepend(string.Create(CultureInfo.InvariantCulture, $"{findings[0].Head} x{findings.Length}; {findings[0].Advice}"));
}

internal readonly record struct AdvisedFinding(string Text, string Head, string Place, string Advice)
{
    private const string Category = " Policy ";
    private const string Separator = "; ";

    public static AdvisedFinding Parsed(string text)
    {
        var head = text.IndexOf(Category, StringComparison.Ordinal);
        var advice = head < 0 ? -1 : text.IndexOf(Separator, head, StringComparison.Ordinal);

        return advice < 0
            ? new(text, text, string.Empty, string.Empty)
            : new(text, text[..(head + Category.Length - 1)], text[(head + Category.Length)..advice], text[(advice + Separator.Length)..]);
    }
}
