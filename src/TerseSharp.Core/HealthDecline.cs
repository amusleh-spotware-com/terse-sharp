namespace TerseSharp.Core;

internal static class HealthDecline
{
    public static bool IsUnscored(PolicyFinding finding) => finding.Health is null;

    public static IEnumerable<PolicyFinding> Charged(IReadOnlyList<PolicyFinding> before, IReadOnlyList<PolicyFinding> after)
    {
        var previous = Lowest(before).ToDictionary(finding => finding.Key, StringComparer.Ordinal);

        foreach (var finding in Lowest(after))
        {
            if (!previous.TryGetValue(finding.Key, out var prior))
                yield return finding;
            else if (finding.Health < (prior.Health ?? CodeHealth.Perfect) && Attributed(prior, finding) is { } charged)
                yield return charged;
        }
    }

    private static PolicyFinding? Attributed(PolicyFinding prior, PolicyFinding after)
    {
        if (prior.Smells.IsDefault || after.Smells.IsDefault)
            return after;

        var added = after.Smells.Except(prior.Smells, StringComparer.Ordinal).ToArray();

        return added is []
            ? null
            : after with { Measured = string.Create(CultureInfo.InvariantCulture, $"code health {after.Health:0.0} - this edit introduced {string.Join(", ", added)}; {prior.Smells.Length} smell(s) were already there") };
    }

    private static IEnumerable<PolicyFinding> Lowest(IReadOnlyList<PolicyFinding> findings) => findings
        .Where(finding => finding.Health is not null)
        .GroupBy(finding => finding.Key, StringComparer.Ordinal)
        .Select(group => group.OrderBy(finding => finding.Health).First());
}
