using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal sealed class DependentPlan(EditedProject[] own, EditedProject[] dependents, bool passed)
{
    private const int WholeShare = 4;

    public async Task<ProjectImpact[]> NamedAsync(SurfaceDelta delta, CancellationToken cancellationToken)
    {
        Project[] searched = [.. own.Concat(dependents).Where(static project => project.After.Language is LanguageNames.CSharp).Select(static project => project.After)];
        var reached = await ReachedDocuments.OfAsync(searched, delta, cancellationToken).ConfigureAwait(false);
        var wanted = new WantedWords(TextWords.Hashed(delta.Names), delta.Creations);
        var impacts = new ProjectImpact?[dependents.Length];

        await Parallel.ForAsync(
            0,
            dependents.Length,
            ParallelWork.Options(cancellationToken),
            async (index, token) => impacts[index] = await JudgedAsync(dependents[index], [.. reached[dependents[index].After.Id]], wanted, token).ConfigureAwait(false)).ConfigureAwait(false);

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

    private async Task<ProjectImpact?> JudgedAsync(EditedProject project, DocumentId[] reached, WantedWords wanted, CancellationToken cancellationToken)
    {
        if (project.After.Language is not LanguageNames.CSharp || reached.Length * WholeShare > project.After.DocumentIds.Count)
            return new ProjectImpact(project, Trees: null);

        var generated = await GeneratedAsync(project, wanted, cancellationToken).ConfigureAwait(false);

        if (reached is [] && generated is { Before: [], After: [] })
            return null;

        var trees = await EditedProject.TreesAsync(project.After, reached, cancellationToken).ConfigureAwait(false);

        return new ProjectImpact(project, new JudgedTrees([.. trees, .. generated.Before], [.. trees, .. generated.After]));
    }

    private async Task<JudgedTrees> GeneratedAsync(EditedProject project, WantedWords wanted, CancellationToken cancellationToken)
    {
        if (!await GeneratedSources.GeneratesAsync(project.After, cancellationToken).ConfigureAwait(false))
            return new([], []);

        if (!passed)
            return await GeneratedSources.TreesAsync(project, cancellationToken).ConfigureAwait(false);

        var naming = await GeneratedSources.NamingAsync(project.Before, wanted, cancellationToken).ConfigureAwait(false);

        return new(naming, naming);
    }
}
