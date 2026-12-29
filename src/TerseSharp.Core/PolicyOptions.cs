using System.Collections.Frozen;
using System.Collections.Immutable;

namespace TerseSharp.Core;

public sealed record PolicyOptions(
    bool Enabled,
    bool AllowOverride,
    int CognitiveThreshold,
    FrozenDictionary<PolicyRule, PolicyLimit> Rules,
    ImmutableArray<string> MeaninglessSuffixes,
    FrozenDictionary<NamingKind, NamingPattern> Naming,
    ImmutableArray<string> Ignored,
    string? Failure,
    string? Path)
{
    public static PolicyOptions Off { get; } = new(
        false,
        true,
        PolicyRules.CognitiveThreshold,
        [],
        [],
        [],
        [],
        null,
        null);

    public static PolicyOptions Defaults { get; } = Off with
    {
        Enabled = true,
        Rules = PolicyRules.All.ToFrozenDictionary(info => info.Rule, info => new PolicyLimit(info.Action, info.Default)),
        Groups = PolicyGroups.All.ToFrozenDictionary(info => info.Group, info => info.Default),
        MeaninglessSuffixes = [.. PolicyRules.MeaninglessSuffixes],
        Naming = NamingDefaults.Patterns,
    };

    public PolicyBanList Bans { get; init; } = PolicyBanList.None;

    public FrozenDictionary<PolicyGroup, PolicyAction> Groups { get; init; } = [];

    public ImmutableHashSet<PolicyRule> Pinned { get; init; } = [];

    public FrozenDictionary<string, PolicyAction> Analyzers { get; init; } = [];

    public FrozenDictionary<string, ImmutableArray<string>> Settings { get; init; } = [];

    public bool Active => Enabled && (!Overrides.IsEmpty || Enforcing);

    private bool Enforcing => Analyzers.Count > 0 || Rules.Any(entry => entry.Value.Action is not PolicyAction.Off);

    public FrozenDictionary<string, PolicyAction> AnalyzerActions() => PolicyGroups.All
        .Where(info => Groups.TryGetValue(info.Group, out var action) && action is not PolicyAction.Off)
        .SelectMany(info => info.Analyzers.Select(id => KeyValuePair.Create(id, Groups[info.Group])))
        .Concat(Analyzers)
        .GroupBy(static entry => entry.Key, StringComparer.OrdinalIgnoreCase)
        .Select(static entries => entries.Last())
        .Where(static entry => entry.Value is not PolicyAction.Off)
        .ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    public PolicyLimit Limit(PolicyRule rule) =>
        Rules.TryGetValue(rule, out var limit) ? limit : new PolicyLimit(PolicyAction.Off, PolicyRules.Of(rule).Default);

    public bool Enforces(PolicyRule rule) => Enabled && Limit(rule).Action is not PolicyAction.Off;

    public int CognitiveLimit()
    {
        var percent = Limit(PolicyRule.CognitiveComplexity).Value;

        return (int)Math.Floor(CognitiveThreshold * (percent / 100.0));
    }

    public string Describe() => string.Create(
        CultureInfo.InvariantCulture,
        $"policy enabled=true rules={Rules.Count(entry => entry.Value.Action is not PolicyAction.Off)} cognitiveThreshold={CognitiveThreshold} allowOverride={AllowOverride}");

    public bool Configured { get; init; }

    public ImmutableArray<PolicyOverride> Overrides { get; init; } = [];

    public bool OverridesBarred { get; init; }

    public long Revision { get; init; }

    public PolicyOptions Unscoped => Overrides.IsEmpty ? this : this with { Overrides = [] };

    public static PolicyOptions Ambient { get; } = Off with
    {
        Enabled = true,
        Rules = new Dictionary<PolicyRule, PolicyLimit>
        {
            [PolicyRule.Comments] = Defaulted(PolicyRule.Comments),
            [PolicyRule.XmlDocs] = Defaulted(PolicyRule.XmlDocs),
        }.ToFrozenDictionary(),
    };

    public PolicyOptions Effective => Configured ? this : Ambient;

    private static PolicyLimit Defaulted(PolicyRule rule) =>
        new(PolicyRules.Of(rule).Action, PolicyRules.Of(rule).Default);

    public IEnumerable<string> EnforcedIds() => PolicyRules.All.Where(info => PolicyScope.MayEnforce(this, info.Rule)).Select(info => info.Id);
}
