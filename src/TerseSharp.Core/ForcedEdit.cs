using System.Diagnostics;
using Microsoft.CodeAnalysis;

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
        var own = await StageAsync(change, plan.Edited, cancellationToken).ConfigureAwait(false);
        var uncompiled = own.Note.Length > 0 ? plan.Dependents.Length : 0;
        var outer = uncompiled > 0 ? new Stage(Skipped(uncompiled), TimeSpan.Zero, TimeSpan.Zero) : await StageAsync(change, plan.Dependents, cancellationToken).ConfigureAwait(false);
        var scope = new GateScope(plan.Narrowed, plan.Edited.Length + plan.Dependents.Length - uncompiled, plan.Realization);

        return new(
            own.Note + outer.Note,
            new AnalysisTiming(plan.Shape, own.Realize + outer.Realize, own.Compile + outer.Compile, TimeSpan.Zero, scope),
            uncompiled);
    }

    private static async Task<Plan> PlannedAsync(SolutionChange change, CompilationDiscard discard, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        ProjectId[] edited = [.. change.Changed.Select(static id => id.ProjectId).Distinct()];
        var narrowed = await EditGate.NarrowedAsync(change.Before, change.After, change.Changed, cancellationToken).ConfigureAwait(false) is not null;
        var dependents = narrowed ? [] : EditGate.Dependents(change.Before, change.Changed);
        var realization = Realization.Measured(change.Before, [.. edited, .. dependents], discard);

        return new(edited, dependents, narrowed, realization, Stopwatch.GetElapsedTime(started));
    }

    private static async Task<Stage> StageAsync(SolutionChange change, ProjectId[] projects, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var current = await EditGate.TallyAsync(change.After, projects, change.Root, cancellationToken).ConfigureAwait(false);
        var compiled = Stopwatch.GetTimestamp();

        if (current.Errors.Count is 0)
            return new(string.Empty, Stopwatch.GetElapsedTime(started, compiled), TimeSpan.Zero);

        var baseline = await EditGate.TallyAsync(change.Before, projects, change.Root, cancellationToken).ConfigureAwait(false);

        return new(ErrorSites.Introduced(baseline.Errors, current.Errors), Stopwatch.GetElapsedTime(started, compiled), Stopwatch.GetElapsedTime(compiled));
    }

    private static string Skipped(int dependents) =>
        string.Create(CultureInfo.InvariantCulture, $"\n{dependents} dependent project(s) not compiled - get_diagnostics lists their errors");

    private readonly record struct Plan(ProjectId[] Edited, ProjectId[] Dependents, bool Narrowed, Realization Realization, TimeSpan Shape);

    private readonly record struct Stage(string Note, TimeSpan Compile, TimeSpan Realize);
}
