using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Microsoft.CodeAnalysis;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.Core;

public static class PolicyGate
{
    public static async Task<PolicyVerdict> EvaluateAsync(
            LoadedWorkspace workspace,
            Solution after,
            IReadOnlyList<DocumentId> changed,
            EditOptions edit,
            CancellationToken cancellationToken)
    {
        var loaded = await PolicyCache.ForAsync(workspace.Root, cancellationToken).ConfigureAwait(false);
        var notice = PolicySettings.Notice(loaded);
        var options = loaded.Effective;

        if (!options.Active)
            return PolicyVerdict.Clean with { Notice = notice };

        var before = new PolicyTarget(workspace.Solution, changed, workspace.Root) { IsRelocation = PolicyRelocation.IsMadeBy(edit.Tool) };
        var target = before with { Solution = after, Held = InOneProject(after, changed) ? workspace.Solution : null };
        var judged = await RenamedUses.AnalyzedAsync(edit.Tool, before, target, cancellationToken).ConfigureAwait(false);
        var (ruled, analyzed) = await RuledAndAnalyzedAsync(before, target, judged, options, cancellationToken).ConfigureAwait(false);

        return Verdict([.. ruled.Findings, .. analyzed.Findings, .. await ChangeFindingsAsync(before, target, options, cancellationToken).ConfigureAwait(false)], options, edit.AllowPolicy) with
        {
            Notice = notice,
            Notes = [.. ruled.Notes, .. analyzed.Notes],
            Skipped = ruled.Skipped,
            Relaxed = Overridden(target, options)
                ? PolicyScope.Relaxed((await IntroducedAsync(before, target, options.Unscoped, cancellationToken).ConfigureAwait(false)).Findings, ruled.Findings, options)
                : [],
        };
    }

    private static bool InOneProject(Solution solution, IReadOnlyList<DocumentId> changed) =>
        changed.Select(id => solution.GetProject(id.ProjectId)?.FilePath).Distinct(PathBoundary.Comparer).Count() is 1;

    private static async Task<PolicyFinding[]> ChangeFindingsAsync(PolicyTarget before, PolicyTarget after, PolicyOptions options, CancellationToken cancellationToken) =>
        [.. await StableNumbers.FindingsAsync(before, after, options, cancellationToken).ConfigureAwait(false), .. await ProtectedPaths.FindingsAsync(before, after, options, cancellationToken).ConfigureAwait(false)];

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

        return Grown([.. unmatched.Where(entry => !Take(named, entry.Key)).Select(entry => entry.Finding)], before, after);
    }

    private static IEnumerable<PolicyFinding> Grown(PolicyFinding[] introduced, IReadOnlyList<PolicyFinding> before, IReadOnlyList<PolicyFinding> after)
    {
        if (!Array.Exists(introduced, IsRelative))
            return introduced;

        var grown = Tally([.. after.Where(IsRelative)], static finding => finding.Path);

        foreach (var finding in before.Where(IsRelative))
            Take(grown, finding.Path);

        return introduced.Where(finding => !IsRelative(finding) || Take(grown, finding.Path));
    }

    private static bool IsRelative(PolicyFinding finding) => finding.Rule is PolicyRule.MemberOrder;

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

    private static async Task<(PolicyScan Ruled, PolicyScan Analyzed)> RuledAndAnalyzedAsync(PolicyTarget before, PolicyTarget after, DocumentId[] judged, PolicyOptions options, CancellationToken cancellationToken)
    {
        var analyzing = Task.Run(() => PolicyAnalyzers.IntroducedAsync(before with { Changed = judged }, after with { Changed = judged }, options, PolicyAnalyzers.Budget, cancellationToken), cancellationToken);
        var ruled = await IntroducedAsync(before, after, options, cancellationToken).ConfigureAwait(false);
        var analyzed = await analyzing.ConfigureAwait(false);

        return (ruled, RenamedUses.Note(judged.Length, after.Changed.Count) is { } note && !PolicyAnalyzerIds.From(options).IsEmpty ? analyzed with { Notes = [.. analyzed.Notes, note] } : analyzed);
    }

    private static async Task<PolicyScan> IntroducedAsync(PolicyTarget before, PolicyTarget after, PolicyOptions options, CancellationToken cancellationToken)
    {
        await NamingProjects.ReadAsync(before, options, cancellationToken).ConfigureAwait(false);

        var held = Task.Run(() => PolicyScan.OfAsync(before, options, cancellationToken), cancellationToken);
        var current = await PolicyScan.OfAsync(after, options, cancellationToken).ConfigureAwait(false);
        var baseline = await held.ConfigureAwait(false);

        return current with
        {
            Findings = after.Introduced(baseline.Findings, current.Findings),
            Notes = [.. baseline.Notes.Union(current.Notes, StringComparer.Ordinal)],
        };
    }

    private static bool Overridden(PolicyTarget target, PolicyOptions options) =>
        !options.Overrides.IsEmpty
            && target.Changed.Any(id => target.Solution.GetDocument(id)?.FilePath is { } path && PolicyScope.Matched(options, PositionFormat.Relative(target.Root, path)) is not null);
}
