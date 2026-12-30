using System.Collections.Immutable;
using System.Diagnostics;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal readonly record struct OutsideTally(Dictionary<string, int> Errors, int ErrorCount, int WarningCount);

internal readonly record struct JudgedTally(EditGate.Tally Baseline, EditGate.Tally Current, OutsideTally Outside, TimeSpan Realized)
{
    public static async Task<JudgedTally> OfAsync(ImpactPlan plan, string root, CancellationToken cancellationToken)
    {
        var judged = new JudgedImpact(plan.Own, plan.Dependents);
        var started = Stopwatch.GetTimestamp();

        await judged.RealizeAsync(cancellationToken).ConfigureAwait(false);

        var realized = Stopwatch.GetTimestamp();
        var warmed = Task.Run(() => judged.BeforeAsync(cancellationToken), cancellationToken);
        var current = await judged.AfterAsync(cancellationToken).ConfigureAwait(false);

        await warmed.ConfigureAwait(false);

        var compiled = Stopwatch.GetTimestamp();
        var baseline = await judged.BeforeAsync(cancellationToken).ConfigureAwait(false);
        var outside = judged.Outside();

        return new(
            EditGate.Tallied(baseline, root),
            EditGate.Tallied(current, root),
            Counted(outside, root),
            Stopwatch.GetElapsedTime(started, realized) + Stopwatch.GetElapsedTime(compiled));
    }

    public Dictionary<string, int> Everywhere(Dictionary<string, int> judged)
    {
        if (Outside.Errors.Count is 0)
            return judged;

        var everywhere = new Dictionary<string, int>(Outside.Errors, StringComparer.Ordinal);

        foreach (var (key, count) in judged)
            everywhere[key] = everywhere.GetValueOrDefault(key) + count;

        return everywhere;
    }

    private static OutsideTally Counted(ImmutableArray<Diagnostic> outside, string root)
    {
        var errors = EditGate.Tallied(outside.Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error), root);

        return new(errors.Errors, errors.ErrorCount, outside.Count(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Warning));
    }
}
