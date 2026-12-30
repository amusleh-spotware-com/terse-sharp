using System.Collections.Frozen;
using System.Collections.Immutable;

namespace TerseSharp.Server.Dashboard;

internal sealed record RuleIdentity(string Id, string Key, string Group, bool Security);

internal static class RuleCatalog
{
    private const string AnalyzerGroup = "analyzers";
    private const string StructureGroup = "structure";

    private static readonly ImmutableArray<string> SecurityPrefixes = ["CA3", "CA5", "CA23", "CA2100"];

    private static readonly FrozenDictionary<PolicyGroup, string> GroupKeys =
        PolicyGroups.All.ToFrozenDictionary(static info => info.Group, static info => info.Key);

    private static readonly FrozenDictionary<string, RuleIdentity> Known = PolicyRules.All
        .Select(static info => new RuleIdentity(info.Id, info.Key, GroupKeys.GetValueOrDefault(info.Group, StructureGroup), info.Group is PolicyGroup.Security))
        .Concat(PolicyGroups.All.SelectMany(static info => info.Analyzers.Select(id => new RuleIdentity(id, id, info.Key, info.Group is PolicyGroup.Security || Guards(id)))))
        .DistinctBy(static rule => rule.Id)
        .ToFrozenDictionary(static rule => rule.Id, StringComparer.Ordinal);

    public static RuleIdentity Identified(string id) => Known.TryGetValue(id, out var rule) ? rule : new(id, id, AnalyzerGroup, Guards(id));

    private static bool Guards(string id) => SecurityPrefixes.Any(prefix => id.StartsWith(prefix, StringComparison.Ordinal));
}
