using TerseSharp.Dashboard.Contracts;

namespace TerseSharp.Server.Dashboard;

internal static class PolicyRulesInUse
{
    private const string Unlisted = "seen";

    public static IEnumerable<RuleUsage> Seen(IReadOnlyList<FindingRow> findings) => findings
        .GroupBy(static row => row.Finding.Id, StringComparer.Ordinal)
        .Select(static group => Hit(Unused(group.Key, Unlisted, null), [.. group]))
        .OrderByDescending(static rule => rule.Hits)
        .ThenBy(static rule => rule.Id, StringComparer.Ordinal);

    public static IEnumerable<RuleUsage> Effective(PolicyOptions options, IReadOnlyList<FindingRow> findings)
    {
        var hits = findings.ToLookup(static row => row.Finding.Id, StringComparer.Ordinal);
        RuleUsage[] declared = [.. Declared(options)];

        return declared
            .Concat(hits.Select(static group => group.Key).Except(declared.Select(static rule => rule.Id), StringComparer.Ordinal).Select(static id => Unused(id, Unlisted, null)))
            .Select(rule => Hit(rule, [.. hits[rule.Id]]))
            .OrderByDescending(static rule => rule.Hits)
            .ThenBy(static rule => rule.Id, StringComparer.Ordinal);
    }

    private static IEnumerable<RuleUsage> Declared(PolicyOptions options) => PolicyRules.All
        .Select(info => (info.Id, Limit: options.Limit(info.Rule)))
        .Select(static rule => Unused(rule.Id, Word(rule.Limit.Action), rule.Limit.Value is 0 ? null : rule.Limit.Value))
        .Concat(options.AnalyzerActions().Select(static analyzer => Unused(analyzer.Key, Word(analyzer.Value), null)))
        .DistinctBy(static rule => rule.Id, StringComparer.Ordinal);

    private static RuleUsage Unused(string id, string action, int? limit)
    {
        var rule = RuleCatalog.Identified(id);

        return new(rule.Id, rule.Key, rule.Group, action, limit) { Security = rule.Security };
    }

    private static RuleUsage Hit(RuleUsage rule, FindingRow[] rows) => rule with
    {
        Rejected = Counted(rows, FindingVerdict.Rejected),
        Warned = Counted(rows, FindingVerdict.Warned),
        Overridden = Counted(rows, FindingVerdict.Overridden),
        Last = rows is [] ? null : rows.Max(static row => row.At),
    };

    private static int Counted(FindingRow[] rows, FindingVerdict verdict) =>
        rows.Where(row => row.Finding.Verdict == verdict).Sum(static row => row.Finding.Count);

    private static string Word(PolicyAction action) => action switch
    {
        PolicyAction.Reject => "reject",
        PolicyAction.Warn => "warn",
        _ => "off",
    };
}
