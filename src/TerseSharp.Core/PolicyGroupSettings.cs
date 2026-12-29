using System.Buffers;
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TerseSharp.Core;

internal static class PolicyGroupSettings
{
    private const string Section = "groups";

    private const string AnalyzerSection = "analyzers";

    private static readonly SearchValues<char> IdCharacters =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_");

    public static PolicyOptions Grouped(PolicyOptions options, JsonObject policy, ImmutableArray<string>.Builder ignored)
    {
        var grouped = options;

        foreach (var (key, value) in Entries(policy, Section, ignored))
        {
            if (PolicyGroups.ByKey(key) is { } info && ActionOf(value, info.Default) is { } action)
                grouped = Applied(grouped, info.Group, action);
            else
                ignored.Add(Section + "." + key);
        }

        return grouped;
    }

    public static PolicyOptions Analyzed(PolicyOptions options, JsonObject policy, ImmutableArray<string>.Builder ignored)
    {
        var analyzers = options.Analyzers.ToDictionary(StringComparer.OrdinalIgnoreCase);

        foreach (var (id, value) in Entries(policy, AnalyzerSection, ignored))
        {
            if (IsAnalyzerId(id) && ActionOf(value, PolicyAction.Warn) is { } action)
                analyzers[id] = action;
            else
                ignored.Add(AnalyzerSection + "." + id);
        }

        return options with { Analyzers = analyzers.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase) };
    }

    public static PolicyOptions Uniform(PolicyOptions options, PolicyAction action) => PolicyGroups.All
        .Where(static info => info.Default is not PolicyAction.Off)
        .Aggregate(
            options with
            {
                Pinned = [],
                Rules = options.Rules.ToFrozenDictionary(
                    static entry => entry.Key,
                    entry => PolicyRules.Of(entry.Key).Group is PolicyGroup.Structure ? entry.Value with { Action = action } : entry.Value),
            },
            (current, info) => Applied(current, info.Group, action));

    private static PolicyOptions Applied(PolicyOptions options, PolicyGroup group, PolicyAction action) => options with
    {
        Groups = options.Groups.Append(KeyValuePair.Create(group, action))
            .GroupBy(static entry => entry.Key)
            .ToFrozenDictionary(static entries => entries.Key, static entries => entries.Last().Value),
        Rules = options.Rules.ToFrozenDictionary(
            static entry => entry.Key,
            entry => Follows(options, entry.Key, group) ? entry.Value with { Action = action } : entry.Value),
    };

    private static bool Follows(PolicyOptions options, PolicyRule rule, PolicyGroup group) =>
        PolicyRules.Of(rule) is { OptIn: false } info && info.Group == group && !options.Pinned.Contains(rule);

    private static bool IsAnalyzerId(string id) =>
        id is { Length: > 2 } && !id.AsSpan().ContainsAnyExcept(IdCharacters) && !DiagnosticIds.IsCompilerId(id);

    private static PolicyAction? ActionOf(JsonNode? value, PolicyAction fallback) => value?.GetValueKind() switch
    {
        JsonValueKind.String => PolicySettings.ParseAction(value.GetValue<string>()),
        JsonValueKind.False => PolicyAction.Off,
        JsonValueKind.True => fallback is PolicyAction.Off ? PolicyAction.Warn : fallback,
        _ => null,
    };

    private static JsonObject Entries(JsonObject policy, string section, ImmutableArray<string>.Builder ignored)
    {
        if (policy[section] is JsonObject entries)
            return entries;

        if (policy[section] is not null)
            ignored.Add(section);

        return [];
    }
}
