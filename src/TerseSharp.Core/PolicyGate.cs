using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public static class PolicyGate
{
    public static async Task<PolicyVerdict> EvaluateAsync(
            LoadedWorkspace workspace,
            Solution after,
            IReadOnlyList<DocumentId> changed,
            bool overridden,
            CancellationToken cancellationToken)
    {
        var loaded = await PolicyCache.ForAsync(workspace.Root, cancellationToken).ConfigureAwait(false);
        var notice = PolicySettings.Notice(loaded);
        var options = loaded.Effective;

        if (!options.Active)
            return PolicyVerdict.Clean with { Notice = notice };

        var before = new PolicyTarget(workspace.Solution, changed, workspace.Root);
        var target = before with { Solution = after };
        var ruled = await IntroducedAsync(before, target, options, cancellationToken).ConfigureAwait(false);
        var analyzed = await PolicyAnalyzers.IntroducedAsync(before, target, options, PolicyAnalyzers.Budget, cancellationToken).ConfigureAwait(false);

        return Verdict([.. ruled.Findings, .. analyzed.Findings], options, overridden) with
        {
            Notice = notice,
            Notes = [.. ruled.Notes, .. analyzed.Notes],
            Skipped = ruled.Skipped,
            Relaxed = Overridden(target, options)
                ? PolicyScope.Relaxed((await IntroducedAsync(before, target, options.Unscoped, cancellationToken).ConfigureAwait(false)).Findings, ruled.Findings, options)
                : [],
        };
    }

    internal static async Task<PolicyScan> ScanAsync(
        LoadedWorkspace workspace,
        IReadOnlyList<DocumentId> documents,
        CancellationToken cancellationToken)
    {
        var options = (await PolicyCache.ForAsync(workspace.Root, cancellationToken).ConfigureAwait(false)).Effective;

        return options.Active
            ? await PolicyScan.OfAsync(new(workspace.Solution, documents, workspace.Root), options, cancellationToken).ConfigureAwait(false)
            : new PolicyScan([], [], []);
    }

    public static PolicyFinding[] Introduced(IReadOnlyList<PolicyFinding> before, IReadOnlyList<PolicyFinding> after) =>
        [.. Matched([.. before.Where(HealthDecline.IsUnscored)], [.. after.Where(HealthDecline.IsUnscored)]), .. HealthDecline.Charged(before, after)];

    internal static PolicyVerdict Verdict(IReadOnlyList<PolicyFinding> introduced, PolicyOptions options, bool overridden) => new(
        [.. introduced.Where(static finding => finding.Action is PolicyAction.Reject)],
        [.. introduced.Where(static finding => finding.Action is PolicyAction.Warn)],
        options.AllowOverride,
        overridden);

    private static IEnumerable<PolicyFinding> Matched(IReadOnlyList<PolicyFinding> before, IReadOnlyList<PolicyFinding> after)
    {
        var exact = Tally(before, static finding => (finding.Key, finding.Measured));
        var named = Tally(before, static finding => finding.Key);
        var unmatched = new List<(PolicyFinding Finding, string Key)>(after.Count);

        foreach (var finding in after)
        {
            var key = finding.Key;

            if (Take(exact, (key, finding.Measured)))
                Take(named, key);
            else
                unmatched.Add((finding, key));
        }

        return unmatched.Where(entry => !Take(named, entry.Key)).Select(entry => entry.Finding);
    }

    private static Dictionary<TKey, int> Tally<TKey>(IReadOnlyList<PolicyFinding> findings, Func<PolicyFinding, TKey> key)
        where TKey : notnull
    {
        var counts = new Dictionary<TKey, int>(findings.Count);

        foreach (var finding in findings)
            CollectionsMarshal.GetValueRefOrAddDefault(counts, key(finding), out _)++;

        return counts;
    }

    internal static bool Take<TKey>(Dictionary<TKey, int> counts, TKey key)
        where TKey : notnull
    {
        if (!counts.TryGetValue(key, out var left) || left is 0)
            return false;

        counts[key] = left - 1;
        return true;
    }

    private static async Task<PolicyScan> IntroducedAsync(PolicyTarget before, PolicyTarget after, PolicyOptions options, CancellationToken cancellationToken)
    {
        var baseline = await PolicyScan.OfAsync(before, options, cancellationToken).ConfigureAwait(false);
        var current = await PolicyScan.OfAsync(after, options, cancellationToken).ConfigureAwait(false);

        return current with
        {
            Findings = await PolicyMoves.SettledAsync(before, after, baseline.Findings, Introduced(baseline.Findings, current.Findings), cancellationToken).ConfigureAwait(false),
            Notes = [.. baseline.Notes.Union(current.Notes, StringComparer.Ordinal)],
        };
    }

    private static bool Overridden(PolicyTarget target, PolicyOptions options) =>
        !options.Overrides.IsEmpty
            && target.Changed.Any(id => target.Solution.GetDocument(id)?.FilePath is { } path && PolicyScope.Matched(options, PositionFormat.Relative(target.Root, path)) is not null);
}
