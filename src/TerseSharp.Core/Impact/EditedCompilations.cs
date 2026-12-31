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

        var compilation = await ReplacedAsync(before, project, changed, cancellationToken).ConfigureAwait(false);
        var reached = project.Before.Solution.GetProjectDependencyGraph().GetProjectsThatTransitivelyDependOnThisProject(project.Before.Id);

        Hold(project, [.. reached], new() { [project.After.Id] = compilation });
        ExtendedNames.Derive(before, compilation, PathsOf(project, changed));
    }

    public static async Task<Compilation> ReplacedAsync(Compilation before, EditedProject project, IReadOnlyList<DocumentId> changed, CancellationToken cancellationToken)
    {
        var compilation = before;

        foreach (var id in changed.Where(id => id.ProjectId == project.After.Id))
            compilation = Replaced(compilation, await TreeAsync(project.Before, id, cancellationToken).ConfigureAwait(false), await TreeAsync(project.After, id, cancellationToken).ConfigureAwait(false));

        return compilation;
    }

    public static string[] PathsOf(EditedProject project, IReadOnlyList<DocumentId> changed) =>
        [.. changed.Where(id => id.ProjectId == project.After.Id).Select(id => (project.After.GetDocument(id) ?? project.Before.GetDocument(id))?.FilePath).OfType<string>()];

    public static void Hold(EditedProject project, HashSet<ProjectId> reached, Dictionary<ProjectId, Compilation> edited)
    {
        var known = BySolution.TryGetValue(project.Before.Solution, out var before) ? before.Where(entry => !reached.Contains(entry.Key) && !edited.ContainsKey(entry.Key)) : [];

        BySolution.AddOrUpdate(project.After.Solution, new(known.Concat(edited)));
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
