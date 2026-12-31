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

        whole = !edited && impact.Trees is { After: var judged } && Array.Exists(judged, tree => WholeOnly.NeedsOthers(compilation.GetSemanticModel(tree), cancellationToken));

        if (!whole && impact.Trees is { } trees)
        {
            var found = TreeDiagnostics.Of(compilation, trees.After, cancellationToken);

            whole = SuppressedDiagnostics.Suppresses(project, found);

            if (!whole)
                return Carried(compilation, found.AddRange(await UnseenAsync(trees.Before, cancellationToken).ConfigureAwait(false)));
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

        return edited
            ? TreeDiagnostics.Within(await SuppressedDiagnostics.CompilerAsync(project, compilation, cancellationToken).ConfigureAwait(false), trees.Before)
            : SuppressedDiagnostics.Unsuppressed(project, TreeDiagnostics.Of(compilation, trees.Before, cancellationToken));
    }

    private async Task<ImmutableArray<Diagnostic>> UnseenAsync(SyntaxTree[] trees, CancellationToken cancellationToken)
    {
        var held = TreeDiagnostics.Within(Held, trees);

        return held.IsEmpty || await impact.Project.Before.CompiledAsync(cancellationToken).ConfigureAwait(false) is not { } compilation
            ? held
            : TreeDiagnostics.Except(held, TreeDiagnostics.Of(compilation, trees, cancellationToken));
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
