using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal sealed class DependentPlan(EditedProject[] own, EditedProject[] dependents, bool passed)
{
    private const int WholeShare = 4;

    public Task<ReachedFiles> ReachedAsync(SurfaceDelta delta, CancellationToken cancellationToken) =>
        ReachedDocuments.OfAsync([.. own, .. dependents], delta, cancellationToken);

    public async Task<ProjectImpact[]> NamedAsync(EditedProject[] projects, ReachedFiles reached, CancellationToken cancellationToken)
    {
        var impacts = new ProjectImpact?[projects.Length];

        await Parallel.ForAsync(
            0,
            projects.Length,
            ParallelWork.Options(cancellationToken),
            async (index, token) => impacts[index] = await JudgedAsync(projects[index], reached, token).ConfigureAwait(false)).ConfigureAwait(false);

        return [.. impacts.OfType<ProjectImpact>()];
    }

    public async Task<bool> AreRegeneratedAsync(CancellationToken cancellationToken)
    {
        var same = true;

        await Parallel.ForEachAsync(
            passed ? dependents : [],
            ParallelWork.Options(cancellationToken),
            async (project, token) =>
            {
                if (await GeneratedSources.GeneratesAsync(project.Before, token).ConfigureAwait(false) && !await HeldGenerators.AreSameAsync(project, token).ConfigureAwait(false))
                    Volatile.Write(ref same, false);
            }).ConfigureAwait(false);

        return same;
    }

    private async Task<ProjectImpact?> JudgedAsync(EditedProject project, ReachedFiles reached, CancellationToken cancellationToken)
    {
        var documents = reached.Documents(project.After.Id);

        if (project.After.Language is not LanguageNames.CSharp || documents.Length * WholeShare > project.After.DocumentIds.Count)
            return new ProjectImpact(project, Trees: null);

        var generated = await GeneratedAsync(project, reached.Generated(project.After.Id), cancellationToken).ConfigureAwait(false);

        if (documents is [] && generated is { Before: [], After: [] })
            return null;

        var trees = await EditedProject.TreesAsync(project.After, documents, cancellationToken).ConfigureAwait(false);

        return new ProjectImpact(project, new JudgedTrees([.. trees, .. generated.Before], [.. trees, .. generated.After]));
    }

    private async Task<JudgedTrees> GeneratedAsync(EditedProject project, SyntaxTree[] reached, CancellationToken cancellationToken)
    {
        if (passed)
            return new(reached, reached);

        return await GeneratedSources.GeneratesAsync(project.After, cancellationToken).ConfigureAwait(false)
            ? new(await GeneratedSources.CompiledAsync(project.Before, cancellationToken).ConfigureAwait(false), await GeneratedSources.CompiledAsync(project.After, cancellationToken).ConfigureAwait(false))
            : new([], []);
    }
}
