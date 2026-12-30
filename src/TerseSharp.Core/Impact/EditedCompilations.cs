using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.Core.Impact;

internal static class EditedCompilations
{
    private static readonly ConditionalWeakTable<Solution, ConcurrentDictionary<ProjectId, Compilation>> BySolution = [];

    public static Task<Compilation?> CompiledAsync(this Project project, CancellationToken cancellationToken) =>
        BySolution.TryGetValue(project.Solution, out var edited) && edited.TryGetValue(project.Id, out var compilation)
            ? Task.FromResult<Compilation?>(compilation)
            : project.GetCompilationAsync(cancellationToken);

    public static Compilation? Realized(this Project project)
    {
        if (BySolution.TryGetValue(project.Solution, out var edited) && edited.TryGetValue(project.Id, out var held))
            return held;

        return project.TryGetCompilation(out var compilation) ? compilation : null;
    }

    public static async Task<SemanticModel?> ModelAsync(this Document document, CancellationToken cancellationToken) =>
        await document.Project.CompiledAsync(cancellationToken).ConfigureAwait(false) is { } compilation
        && await document.GetSyntaxTreeAsync(cancellationToken).ConfigureAwait(false) is { } tree
        && compilation.ContainsSyntaxTree(tree)
            ? compilation.GetSemanticModel(tree)
            : await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);

    public static async Task DeriveAsync(EditedProject project, IReadOnlyList<DocumentId> changed, CancellationToken cancellationToken)
    {
        if (await project.Before.CompiledAsync(cancellationToken).ConfigureAwait(false) is not { } before)
            return;

        var compilation = before;
        DocumentId[] own = [.. changed.Where(id => id.ProjectId == project.After.Id)];

        foreach (var id in own)
            compilation = Replaced(compilation, await TreeAsync(project.Before, id, cancellationToken).ConfigureAwait(false), await TreeAsync(project.After, id, cancellationToken).ConfigureAwait(false));

        var held = Kept(project);

        held[project.After.Id] = compilation;
        BySolution.AddOrUpdate(project.After.Solution, held);
        ExtendedNames.Derive(before, compilation, [.. own.Select(id => (project.After.GetDocument(id) ?? project.Before.GetDocument(id))?.FilePath).OfType<string>()]);
    }

    private static ConcurrentDictionary<ProjectId, Compilation> Kept(EditedProject project)
    {
        if (!BySolution.TryGetValue(project.Before.Solution, out var known))
            return [];

        var reached = project.Before.Solution.GetProjectDependencyGraph().GetProjectsThatTransitivelyDependOnThisProject(project.Before.Id);

        return new(known.Where(entry => !reached.Contains(entry.Key)));
    }

    public static void Forget(Solution solution) => BySolution.Remove(solution);

    public static void Hold(Solution solution, ProjectId project, Compilation compilation) =>
        BySolution.GetOrAdd(solution, static _ => [])[project] = compilation;

    public static void Settle(Solution solution, IEnumerable<ProjectId> passed)
    {
        if (!BySolution.TryGetValue(solution, out var held))
            return;

        foreach (var project in passed)
            held.TryRemove(project, out _);
    }

    private static Compilation Replaced(Compilation compilation, SyntaxTree? before, SyntaxTree? after) => (before, after) switch
    {
        ({ } old, { } edited) => compilation.ReplaceSyntaxTree(old, edited),
        (null, { } arrived) => compilation.AddSyntaxTrees(arrived),
        ({ } gone, null) => compilation.RemoveSyntaxTrees(gone),
        _ => compilation,
    };

    private static async Task<SyntaxTree?> TreeAsync(Project project, DocumentId id, CancellationToken cancellationToken) =>
        project.GetDocument(id) is { } document ? await document.GetSyntaxTreeAsync(cancellationToken).ConfigureAwait(false) : null;
}
