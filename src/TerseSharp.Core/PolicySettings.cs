using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TerseSharp.Core;

public static class PolicySettings
{
    private const string LimitKey = "limit";

    private const string ActionKey = "action";

    public static async Task<PolicyOptions> LoadAsync(string directory, CancellationToken cancellationToken) =>
        await LoadAsync(await TerseConfigFile.PolicyChainAsync(directory, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);

    public static PolicyOptions Parse(string json) => Parse(json, PolicyOptions.Off);

    public static string? Notice(PolicyOptions options) => options switch
    {
        { Failure: { } failure } => string.Create(
            CultureInfo.InvariantCulture,
            $"terse: {options.Path} policy could not be read - {failure}; {(options.Effective.Active && options.Configured ? "the rules already in force still apply" : "policy is off")}"),
        { Ignored: [_, ..] ignored } => string.Create(
            CultureInfo.InvariantCulture,
            $"terse: policy ignored {string.Join(", ", ignored)} - policy keys are {string.Join(", ", PolicyKeys.Order())}, rules are {PolicyRules.Keys()}, naming kinds are {NamingDefaults.Keys()}"),
        _ => null,
    };

    private static PolicyOptions Read(JsonObject? root, PolicyOptions seed)
    {
        if (root?["policy"] is not JsonObject policy)
            return seed;

        if (Flag(policy, "enabled") is false)
            return PolicyOptions.Off with { Configured = true, OverridesBarred = seed.OverridesBarred };

        var ignored = Ignoring(seed, policy);
        var inherited = Seeded(seed, policy);

        var options = inherited with
        {
            Configured = true,
            OverridesBarred = seed.OverridesBarred,
            AllowOverride = Flag(policy, "allowOverride") ?? inherited.AllowOverride,
            CognitiveThreshold = Number(policy, "cognitiveThreshold") ?? inherited.CognitiveThreshold,
        };

        var sectioned = Sections(Uniform(options, policy, ignored), policy, ignored);

        return PolicyOverrideSettings.With(sectioned, policy, ignored) with { Ignored = ignored.ToImmutable() };
    }

    private static ImmutableArray<string>.Builder Ignoring(PolicyOptions seed, JsonObject policy)
    {
        var ignored = ImmutableArray.CreateBuilder<string>();

        ignored.AddRange(seed.Ignored);
        ignored.AddRange(policy.Select(static entry => entry.Key).Where(static key => !PolicyKeys.Contains(key)));

        return ignored;
    }

    private static PolicyOptions Sections(PolicyOptions options, JsonObject policy, ImmutableArray<string>.Builder ignored) =>
        WithNaming(WithSuffixes(WithRules(options, policy, ignored), policy, ignored), policy, ignored);

    private static PolicyOptions Uniform(PolicyOptions options, JsonObject policy, ImmutableArray<string>.Builder ignored)
    {
        if (policy[ActionKey] is not { } declared)
            return options;

        if (declared.GetValueKind() is not JsonValueKind.String || ParseAction(declared.GetValue<string>()) is not { } action)
        {
            ignored.Add(ActionKey);

            return options;
        }

        return options with { Rules = options.Rules.ToFrozenDictionary(entry => entry.Key, entry => entry.Value with { Action = action }) };
    }

    private static PolicyOptions WithRules(PolicyOptions options, JsonObject policy, ImmutableArray<string>.Builder ignored)
    {
        if (policy["rules"] is not { } declared)
            return options;

        if (declared is not JsonObject entries)
        {
            ignored.Add("rules");

            return options;
        }

        var rules = options.Rules.ToDictionary();

        foreach (var entry in entries)
            Route(entry, rules, options, ignored);

        return options with { Rules = rules.ToFrozenDictionary() };
    }

    private static void Route(
        KeyValuePair<string, JsonNode?> entry,
        Dictionary<PolicyRule, PolicyLimit> rules,
        PolicyOptions options,
        ImmutableArray<string>.Builder ignored)
    {
        ignored.AddRange(Unrecognised(entry.Value).Select(part => entry.Key + "." + part));

        if (PolicyRules.ByKey(entry.Key) is { } info && Limit(entry.Value, options.Limit(info.Rule), info) is { } limit)
            rules[info.Rule] = limit;
        else
            ignored.Add(entry.Key);
    }

    private static PolicyLimit? Limit(JsonNode? node, PolicyLimit current, PolicyRuleInfo info) =>
        Delta(node, info)?.Applied(current);

    internal static IEnumerable<string> Unrecognised(JsonNode? node) => node is JsonObject declared
        ? declared.Select(pair => pair.Key).Where(key => key switch { ActionKey => false, LimitKey => Number(declared, key) is null, _ => true })
        : [];

    internal static PolicyRuleDelta? Delta(JsonNode? node, PolicyRuleInfo info) => node?.GetValueKind() switch
    {
        JsonValueKind.False => new PolicyRuleDelta(info.Rule, PolicyAction.Off, null),
        JsonValueKind.True => new PolicyRuleDelta(info.Rule, null, null),
        JsonValueKind.Number when node.AsValue().TryGetValue<int>(out var value) && value >= 0 => new PolicyRuleDelta(info.Rule, null, value),
        JsonValueKind.Object => Detailed(node.AsObject(), info),
        _ => null,
    };

    private static PolicyRuleDelta? Detailed(JsonObject declared, PolicyRuleInfo info)
    {
        if (declared[ActionKey] is not { } named)
            return new PolicyRuleDelta(info.Rule, null, Number(declared, LimitKey));

        return named.GetValueKind() is JsonValueKind.String && ParseAction(named.GetValue<string>()) is { } action
            ? new PolicyRuleDelta(info.Rule, action, Number(declared, LimitKey))
            : null;
    }

    private static PolicyOptions WithSuffixes(PolicyOptions options, JsonObject policy, ImmutableArray<string>.Builder ignored)
    {
        if (policy["meaninglessSuffixes"] is not { } declared)
            return options;

        if (declared is not JsonArray entries || entries.Any(entry => entry?.GetValueKind() is not JsonValueKind.String))
        {
            ignored.Add("meaninglessSuffixes");

            return options;
        }

        return options with { MeaninglessSuffixes = [.. entries.Select(entry => entry!.GetValue<string>())] };
    }

    private static PolicyOptions WithNaming(PolicyOptions options, JsonObject policy, ImmutableArray<string>.Builder ignored)
    {
        if (policy["naming"] is not { } declared)
            return options;

        if (declared is not JsonObject entries)
        {
            ignored.Add("naming");

            return options;
        }

        var patterns = options.Naming.ToDictionary();

        foreach (var entry in entries)
            Name(entry, patterns, ignored);

        return options with { Naming = patterns.ToFrozenDictionary() };
    }

    private static void Name(
        KeyValuePair<string, JsonNode?> entry,
        Dictionary<NamingKind, NamingPattern> patterns,
        ImmutableArray<string>.Builder ignored)
    {
        if (NamingDefaults.Parse(entry.Key) is not { } kind || entry.Value?.GetValueKind() is not JsonValueKind.String)
        {
            ignored.Add(entry.Key);

            return;
        }

        if (NamingPattern.Create(kind, entry.Value.GetValue<string>()) is not { } pattern)
        {
            ignored.Add(entry.Key);

            return;
        }

        patterns[kind] = pattern;
    }

    private static PolicyAction? ParseAction(string value) => value.ToLowerInvariant() switch
    {
        "reject" => PolicyAction.Reject,
        "warn" => PolicyAction.Warn,
        "off" => PolicyAction.Off,
        _ => null,
    };

    private static bool? Flag(JsonObject declared, string key) =>
        declared[key]?.GetValueKind() switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null,
        };

    private static int? Number(JsonObject declared, string key) =>
        declared[key] is { } node && node.GetValueKind() is JsonValueKind.Number && node.AsValue().TryGetValue<int>(out var value) && value >= 0
            ? value
            : null;

    public static PolicyOptions Parse(string json, PolicyOptions seed)
    {
        try
        {
            return Read(JsonNode.Parse(json) as JsonObject, seed);
        }
        catch (JsonException exception)
        {
            return PolicyOptions.Off with { Configured = true, Failure = exception.Message };
        }
    }

    private static async Task<PolicyOptions> ApplyAsync(PolicyOptions seed, string path, CancellationToken cancellationToken)
    {
        try
        {
            var file = new FileInfo(path);

            if (file.Length > TerseConfigFile.MaxBytes)
                return Failed(seed, path, TerseConfigFile.Oversized(file.Length));

            var parsed = Parse(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false), seed);

            if (parsed.Failure is { } failure)
                return Failed(seed, path, failure);

            return ReferenceEquals(parsed, seed) ? seed : parsed with { Path = path, Ignored = Qualified(seed, parsed, path) };
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Failed(seed, path, exception.Message);
        }
    }

    private static PolicyOptions Seeded(PolicyOptions seed, JsonObject policy) => seed switch
    {
        { Configured: true, Enabled: true } => seed,
        { Configured: true } when Flag(policy, "enabled") is not true => seed,
        _ => PolicyOptions.Defaults,
    };

    public static Task<PolicyOptions> LoadAsync(IReadOnlyList<string> chain, CancellationToken cancellationToken) =>
        LoadAsync(chain, TerseConfigFile.Global(TerseConfigFile.Home()), cancellationToken);

    public static async Task<PolicyOptions> LoadAsync(IReadOnlyList<string> chain, string? home, CancellationToken cancellationToken)
    {
        var options = PolicyOptions.Off;

        foreach (var path in chain)
        {
            options = await ApplyAsync(options, path, cancellationToken).ConfigureAwait(false);

            if (options.Failure is not null)
                return options;

            if (string.Equals(path, home, StringComparison.OrdinalIgnoreCase))
                options = options with { OverridesBarred = !options.AllowOverride };
        }

        return options;
    }

    private static PolicyOptions Failed(PolicyOptions seed, string path, string failure) =>
        seed with { Configured = true, Path = path, Failure = failure };

    private static ImmutableArray<string> Qualified(PolicyOptions seed, PolicyOptions parsed, string path) =>
        [.. seed.Ignored, .. parsed.Ignored.Skip(seed.Ignored.Length).Select(key => path + ": " + key)];
}
