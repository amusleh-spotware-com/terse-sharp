using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace TerseSharp.Core;

public sealed record PolicyRuleDelta(PolicyRule Rule, PolicyAction? Action, int? Value)
{
    public ImmutableArray<KeyValuePair<string, ImmutableArray<string>>> Settings { get; init; } = [];

    public PolicyLimit Applied(PolicyLimit current) => new(Action ?? Enabled(current.Action), Value ?? current.Value);

    public PolicyOptions Applied(PolicyOptions options)
    {
        var rules = options.Rules.ToDictionary();

        rules[Rule] = Applied(options.Limit(Rule));

        return options with
        {
            Rules = rules.ToFrozenDictionary(),
            Pinned = options.Pinned.Add(Rule),
            Settings = PolicyRuleSettings.Merged(options.Settings, Settings),
        };
    }

    private PolicyAction Enabled(PolicyAction action) => (action, PolicyRules.Of(Rule)) switch
    {
        (PolicyAction.Off, { Group: not PolicyGroup.Structure, Action: PolicyAction.Off }) => PolicyAction.Warn,
        (PolicyAction.Off, var info) => info.Action,
        _ => action,
    };
}

public readonly record struct PolicyMatch(PolicyOverride Override, string Glob, int Specificity)
{
    public string? Label(PolicyRule rule) => Override.Names(rule) ? Glob : null;
}

public readonly record struct PolicyScope(PolicyOptions Options, PolicyMatch? Match)
{
    private static readonly ConditionalWeakTable<PolicyOptions, ScopedOptions> Cache = [];

    public static PolicyScope For(PolicyOptions options, string path)
    {
        if (options.Overrides.IsEmpty)
            return new PolicyScope(options, null);

        var cached = Cache.GetValue(options, static loaded => new ScopedOptions(loaded));

        return Matched(options, path) is { } match ? new PolicyScope(cached.Applied(match.Override), match) : new PolicyScope(cached.Unscoped, null);
    }

    public static PolicyMatch? Matched(PolicyOptions options, string path)
    {
        if (options.Overrides.IsEmpty || Path.IsPathRooted(path))
            return null;

        PolicyMatch? best = null;

        foreach (var candidate in options.Overrides)
        {
            if (candidate.Match(path) is { } match && match.Specificity >= (best?.Specificity ?? -1))
                best = match;
        }

        return best;
    }

    public static bool MayEnforce(PolicyOptions options, PolicyRule rule) =>
        options.Enforces(rule) || (options.Enabled && options.Overrides.Any(entry => entry.Names(rule)));

    public static ImmutableArray<PolicyFinding> Relaxed(IReadOnlyList<PolicyFinding> unscoped, IReadOnlyList<PolicyFinding> scoped, PolicyOptions options)
    {
        if (options.Overrides.IsEmpty || unscoped.Count is 0)
            return [];

        var kept = scoped.Select(finding => finding.Key).ToHashSet(StringComparer.Ordinal);

        return [.. unscoped.Where(finding => !kept.Contains(finding.Key)).Select(finding => Labelled(finding, options)).OfType<PolicyFinding>()];
    }

    private static PolicyFinding? Labelled(PolicyFinding finding, PolicyOptions options) =>
        Matched(options, finding.Path)?.Label(finding.Rule) is { } label ? finding with { Override = label } : null;

    private sealed class ScopedOptions(PolicyOptions options)
    {
        private readonly ConcurrentDictionary<PolicyOverride, PolicyOptions> applied = new(ReferenceEqualityComparer.Instance);

        public PolicyOptions Unscoped { get; } = options.Unscoped;

        public PolicyOptions Applied(PolicyOverride entry) =>
            applied.GetOrAdd(entry, static (key, loaded) => key.Applied(loaded), options);
    }
}

public sealed record PolicyOverride(ImmutableArray<string> Paths, ImmutableArray<PolicyRuleDelta> Rules)
{
    private static readonly SearchValues<char> Wildcards = SearchValues.Create("*?{},");

    private ImmutableArray<FileGlob> Globs { get; } = [.. Paths.Select(path => FileGlob.Compile(Normalized(path)))];

    private ImmutableArray<int> Weights { get; } = [.. Paths.Select(Specificity)];

    public PolicyMatch? Match(string relativePath)
    {
        PolicyMatch? best = null;

        for (var index = 0; index < Paths.Length; index++)
        {
            if (Weights[index] > (best?.Specificity ?? -1) && Globs[index].MatchesRelative(relativePath))
                best = new PolicyMatch(this, Paths[index], Weights[index]);
        }

        return best;
    }

    public bool Names(PolicyRule rule) => Rules.Any(delta => delta.Rule == rule);

    public PolicyOptions Applied(PolicyOptions options) =>
        Rules.Aggregate(options, static (current, delta) => delta.Applied(current)) with { Overrides = [] };

    public static bool IsUsablePath(string path) => Trimmed(path).Length > 0;

    private static string Normalized(string path)
    {
        var trimmed = Trimmed(path);

        return trimmed switch
        {
            [.., '/'] => trimmed + "**",
            _ when trimmed.AsSpan().IndexOfAny(Wildcards) < 0 => string.Create(CultureInfo.InvariantCulture, $"{{{trimmed},{trimmed}/**}}"),
            _ => trimmed,
        };
    }

    private static string Trimmed(string path)
    {
        var slashed = path.Replace('\\', '/').Trim();

        return slashed.StartsWith("./", StringComparison.Ordinal) ? slashed[2..].TrimStart('/') : slashed.TrimStart('/');
    }

    private static int Specificity(string path)
    {
        var literal = 0;

        foreach (var character in Trimmed(path))
            literal += Wildcards.Contains(character) ? 0 : 1;

        return literal;
    }
}
