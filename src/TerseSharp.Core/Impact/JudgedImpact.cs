using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal sealed class JudgedImpact(ProjectImpact[] own, ProjectImpact[] dependents)
{
    private readonly JudgedProject[] projects = [.. own.Select(static impact => new JudgedProject(impact, edited: true)), .. dependents.Select(static impact => new JudgedProject(impact, edited: false))];

    public async Task RealizeAsync(CancellationToken cancellationToken)
    {
        foreach (var project in projects)
            await project.RealizeAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<ImmutableArray<Diagnostic>> AfterAsync(CancellationToken cancellationToken) =>
        GatheredAsync(static (project, token) => project.AfterAsync(token), cancellationToken);

    public Task<ImmutableArray<Diagnostic>> BeforeAsync(CancellationToken cancellationToken) =>
        GatheredAsync(static (project, token) => project.BeforeAsync(token), cancellationToken);

    public ImmutableArray<Diagnostic> Outside() => [.. projects.SelectMany(static project => project.Outside())];

    private async Task<ImmutableArray<Diagnostic>> GatheredAsync(Func<JudgedProject, CancellationToken, Task<ImmutableArray<Diagnostic>>> judge, CancellationToken cancellationToken)
    {
        if (projects is [var only])
            return await judge(only, cancellationToken).ConfigureAwait(false);

        var found = new ConcurrentBag<ImmutableArray<Diagnostic>>();

        await Parallel.ForEachAsync(
            projects,
            ParallelWork.Options(cancellationToken),
            async (project, token) => found.Add(await judge(project, token).ConfigureAwait(false))).ConfigureAwait(false);

        return [.. found.SelectMany(static diagnostics => diagnostics)];
    }
}
