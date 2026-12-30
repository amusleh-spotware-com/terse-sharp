using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal sealed class JudgedProject(ProjectImpact impact, bool edited)
{
    private bool whole = impact.Whole;
    private ImmutableArray<Diagnostic> known;

    private ImmutableArray<Diagnostic> Held => known.IsDefault ? [] : known;

    public async Task RealizeAsync(CancellationToken cancellationToken)
    {
        if (edited && await impact.Project.Before.CompiledAsync(cancellationToken).ConfigureAwait(false) is { } compilation)
            known = await SuppressedDiagnostics.CompilerAsync(impact.Project.Before, compilation, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ImmutableArray<Diagnostic>> AfterAsync(CancellationToken cancellationToken)
    {
        var project = impact.Project.After;

        if (await project.CompiledAsync(cancellationToken).ConfigureAwait(false) is not { } compilation)
            return [];

        whole = impact.Trees is { After: var judged } && Array.Exists(judged, tree => WholeOnly.MayReport(compilation.GetSemanticModel(tree), cancellationToken));

        if (!whole && impact.Trees is { } trees)
        {
            var found = TreeDiagnostics.Of(compilation, trees.After, cancellationToken);

            whole = SuppressedDiagnostics.Suppresses(project, found);

            if (!whole)
                return Carried(compilation, found.AddRange(TreeDiagnostics.Within(Held, trees.Before).RemoveAll(static diagnostic => !FieldUses.Warnings.Contains(diagnostic.Id))));
        }

        return await SuppressedDiagnostics.CompilerAsync(project, compilation, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ImmutableArray<Diagnostic>> BeforeAsync(CancellationToken cancellationToken)
    {
        var project = impact.Project.Before;

        if (await project.CompiledAsync(cancellationToken).ConfigureAwait(false) is not { } compilation)
            return [];

        if (whole || impact.Trees is not { } trees)
            return await SuppressedDiagnostics.CompilerAsync(project, compilation, cancellationToken).ConfigureAwait(false);

        if (!edited && !SuppressedDiagnostics.Diagnosed(compilation))
            return SuppressedDiagnostics.Unsuppressed(project, TreeDiagnostics.Of(compilation, trees.Before, cancellationToken));

        var held = TreeDiagnostics.Within(await SuppressedDiagnostics.CompilerAsync(project, compilation, cancellationToken).ConfigureAwait(false), trees.Before);

        return edited ? held : held.RemoveAll(static diagnostic => FieldUses.Warnings.Contains(diagnostic.Id));
    }

    public ImmutableArray<Diagnostic> Outside() =>
        whole || !edited || impact.Trees is not { } trees ? [] : TreeDiagnostics.Without(Held, trees.Before);

    private static int Errors(ImmutableArray<Diagnostic> found) => found.Count(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error);

    private ImmutableArray<Diagnostic> Carried(Compilation compilation, ImmutableArray<Diagnostic> found)
    {
        if (!known.IsDefault && impact.Trees is { } trees && Errors(found) <= Errors(TreeDiagnostics.Within(Held, trees.Before)))
            SuppressedDiagnostics.Carry(compilation, Outside().AddRange(found));

        return found;
    }
}
