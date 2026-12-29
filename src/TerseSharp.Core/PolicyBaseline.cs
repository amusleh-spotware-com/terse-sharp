using System.Collections.Frozen;

namespace TerseSharp.Core;

internal sealed class PolicyBaseline(FrozenSet<string> names, FrozenDictionary<string, int> counts)
{
    public static PolicyBaseline Empty { get; } = new([], FrozenDictionary<string, int>.Empty);

    public static PolicyBaseline From(IReadOnlyList<PolicyFinding> findings) => new(
        findings.Where(finding => JudgesAName(finding.Rule)).Select(Named).ToFrozenSet(StringComparer.Ordinal),
        findings
            .Select(PolicyCount.From)
            .OfType<PolicyCount>()
            .GroupBy(count => count.Subject, StringComparer.Ordinal)
            .ToFrozenDictionary(group => group.Key, group => group.Min(count => count.Measure), StringComparer.Ordinal));

    public static bool Judges(PolicyRule rule) => JudgesAName(rule) || PolicyCount.Judges(rule);

    public bool Held(PolicyFinding finding) => PolicyCount.From(finding) is { } count
        ? counts.TryGetValue(count.Subject, out var before) && count.Measure <= before
        : names.Contains(Named(finding));

    private static bool JudgesAName(PolicyRule rule) =>
        rule is PolicyRule.MethodNameLength or PolicyRule.MeaninglessSuffix or PolicyRule.Naming;

    private static string Named(PolicyFinding finding) => finding.Key + "|" + finding.Measured;
}
