using Microsoft.CodeAnalysis;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.Core.Impact;

internal static class PassedReferences
{
    public static async Task<bool> ArePassedAsync(EditedProject own, EditedProject[] dependents, CancellationToken cancellationToken)
    {
        if (await own.After.CompiledAsync(cancellationToken).ConfigureAwait(false) is not { } edited)
            return false;

        var passed = new Dictionary<ProjectId, Compilation> { [own.After.Id] = edited };
        var reached = dependents.ToDictionary(static project => project.Before.Id);
        var ordered = own.Before.Solution.GetProjectDependencyGraph().GetTopologicallySortedProjects(cancellationToken);

        foreach (var project in ordered.Select(id => reached.GetValueOrDefault(id).Before).OfType<Project>())
        {
            if (project.Language is not LanguageNames.CSharp || await project.CompiledAsync(cancellationToken).ConfigureAwait(false) is not { } before || Passed(project, before, passed) is not { } after)
                return false;

            passed[project.Id] = after;
        }

        foreach (var (id, compilation) in passed)
            EditedCompilations.Hold(own.After.Solution, id, compilation);

        return true;
    }

    public static async Task<bool> AreDerivedAsync(EditedProject[] own, EditedProject[] dependents, IReadOnlyList<DocumentId> changed, CancellationToken cancellationToken)
    {
        var reached = own.Concat(dependents).ToDictionary(static project => project.Before.Id);
        Dictionary<ProjectId, Compilation> derived = [with(reached.Count)];

        foreach (var project in own[0].Before.Solution.GetProjectDependencyGraph().GetTopologicallySortedProjects(cancellationToken).Where(reached.ContainsKey).Select(id => reached[id]))
        {
            if (project.Before.Language is not LanguageNames.CSharp || await project.Before.CompiledAsync(cancellationToken).ConfigureAwait(false) is not { } before)
                return false;

            var edited = await EditedCompilations.ReplacedAsync(before, project, changed, cancellationToken).ConfigureAwait(false);

            if (Passed(project.Before, edited, derived) is not { } after)
                return false;

            derived[project.Before.Id] = after;
            ExtendedNames.Derive(before, after, EditedCompilations.PathsOf(project, changed));
        }

        EditedCompilations.Hold(own[0], [.. reached.Keys], derived);

        return true;
    }

    private static Compilation? Passed(Project project, Compilation compilation, Dictionary<ProjectId, Compilation> passed)
    {
        var renewed = new Dictionary<string, Compilation>(StringComparer.Ordinal);

        foreach (var reference in project.ProjectReferences)
        {
            if (passed.TryGetValue(reference.ProjectId, out var upstream) && !renewed.TryAdd(upstream.AssemblyName ?? string.Empty, upstream))
                return null;
        }

        if (renewed.Count is 0)
            return compilation;

        MetadataReference[] references = [.. compilation.ExternalReferences.Select(reference => Renewed(reference, renewed))];

        return references.Where((reference, index) => reference != compilation.ExternalReferences[index]).Count() == renewed.Count ? compilation.WithReferences(references) : null;
    }

    private static MetadataReference Renewed(MetadataReference reference, Dictionary<string, Compilation> renewed) =>
        reference is CompilationReference { Compilation.AssemblyName: { } name } && renewed.TryGetValue(name, out var upstream)
            ? upstream.ToMetadataReference(reference.Properties.Aliases, reference.Properties.EmbedInteropTypes)
            : reference;
}
