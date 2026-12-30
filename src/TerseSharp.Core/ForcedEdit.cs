using System.Diagnostics;
using Microsoft.CodeAnalysis;
using TerseSharp.Core.Impact;

namespace TerseSharp.Core;

internal readonly record struct ForcedDiagnosis(string? Note, AnalysisTiming Timing = default, int Uncompiled = 0);

internal static class ForcedEdit
{
    public static async Task<ForcedDiagnosis> IntroducedAsync(EditOptions options, SolutionChange change, CompilationDiscard discard, CancellationToken cancellationToken)
    {
        if (!options.AllowErrors || change.Changed.All(id => change.After.GetDocument(id) is null))
            return default;

        var started = Stopwatch.GetTimestamp();

        try
        {
            return await DiagnosedAsync(change, discard, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            return new(
                "\nWARNING errors=uncounted - the edit landed, but counting its new errors stopped on " + failure.GetType().Name + "; get_diagnostics lists them",
                new AnalysisTiming(TimeSpan.Zero, TimeSpan.Zero, Stopwatch.GetElapsedTime(started), TimeSpan.Zero, default));
        }
    }

    private static async Task<ForcedDiagnosis> DiagnosedAsync(SolutionChange change, CompilationDiscard discard, CancellationToken cancellationToken)
    {
        var plan = await PlannedAsync(change, discard, cancellationToken).ConfigureAwait(false);
        var own = await StageAsync(new(plan.Impact.Own, []), change.Root, cancellationToken).ConfigureAwait(false);
        var dependents = plan.Impact.Reached - plan.Impact.Own.Length;
        var uncompiled = own.Note.Length > 0 ? dependents : 0;
        var outer = uncompiled > 0 ? new Stage(Skipped(uncompiled), TimeSpan.Zero, TimeSpan.Zero) : await StageAsync(new([], plan.Impact.Dependents), change.Root, cancellationToken).ConfigureAwait(false);
        var scope = new GateScope(plan.Impact.Narrowed, plan.Impact.Reached - uncompiled, plan.Realization);

        return new(
            own.Note + outer.Note,
            new AnalysisTiming(plan.Shape, own.Realize + outer.Realize, own.Compile + outer.Compile, TimeSpan.Zero, scope),
            uncompiled);
    }

    private static async Task<Plan> PlannedAsync(SolutionChange change, CompilationDiscard discard, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var held = HeldBaselines.Of(change, discard);
        var impact = await ImpactPlanner.PlanAsync(change, cancellationToken).ConfigureAwait(false);

        return new(impact, held.Over(impact.Projects), Stopwatch.GetElapsedTime(started));
    }

    private static async Task<Stage> StageAsync(JudgedImpact judged, string root, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var current = EditGate.Tallied(await judged.AfterAsync(cancellationToken).ConfigureAwait(false), root);
        var compiled = Stopwatch.GetTimestamp();

        if (current.Errors.Count is 0)
            return new(string.Empty, Stopwatch.GetElapsedTime(started, compiled), TimeSpan.Zero);

        var baseline = EditGate.Tallied(await judged.BeforeAsync(cancellationToken).ConfigureAwait(false), root);

        return new(ErrorSites.Introduced(baseline.Errors, current.Errors), Stopwatch.GetElapsedTime(started, compiled), Stopwatch.GetElapsedTime(compiled));
    }

    private static string Skipped(int dependents) =>
        string.Create(CultureInfo.InvariantCulture, $"\n{dependents} dependent project(s) not compiled - get_diagnostics lists their errors");

    private readonly record struct Plan(ImpactPlan Impact, Realization Realization, TimeSpan Shape);

    private readonly record struct Stage(string Note, TimeSpan Compile, TimeSpan Realize);
}
