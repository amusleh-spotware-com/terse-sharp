using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core;

internal sealed record EvaluatedProject(Project Project, EvaluatedBuild Loaded, EvaluatedBuild Other);

internal static class OtherConfiguration
{
    public static async Task<Solution?> OfAsync(Solution loaded, LoadAxes axes, InactiveSite[] sites, CancellationToken cancellationToken) =>
        await EvaluatedAsync(loaded, axes, [.. sites.Select(static site => site.Document)], cancellationToken).ConfigureAwait(false) is { } reached ? Defined(loaded, reached) : null;

    public static async Task<EvaluatedProject[]?> EvaluatedAsync(Solution loaded, LoadAxes axes, DocumentId[] documents, CancellationToken cancellationToken)
    {
        Project[] reached = [.. Reached(loaded, documents)];
        ProjectBuild[] builds = [.. reached.SelectMany(project => Builds(project, axes))];
        var evaluated = builds is [] ? [] : await Task.Run(() => DefinedConstants.Evaluate(builds, cancellationToken), cancellationToken).ConfigureAwait(false);

        return evaluated is null ? null : [.. reached.Index().Select(entry => new EvaluatedProject(entry.Item, evaluated[entry.Index * 2], evaluated[(entry.Index * 2) + 1]))];
    }

    public static string[] Symbols(EvaluatedProject evaluated) =>
        Merged(Swapped(evaluated.Project) ?? [], evaluated.Loaded.Constants, evaluated.Other.Constants);

    public static Solution With(Solution solution, Project project, string[] symbols) =>
        project.ParseOptions is CSharpParseOptions options ? solution.WithProjectParseOptions(project.Id, options.WithPreprocessorSymbols(symbols)) : solution;

    internal static string[] Merged(string[] swapped, string[] loaded, string[] other) =>
        [.. swapped.Except(loaded.Except(other, StringComparer.Ordinal), StringComparer.Ordinal).Union(other, StringComparer.Ordinal)];

    internal static string? Framework(ReadOnlySpan<char> name, ReadOnlySpan<char> path)
    {
        var stem = Path.GetFileNameWithoutExtension(path);

        return name.StartsWith(stem, StringComparison.Ordinal) && name[stem.Length..] is ['(', .. var framework, ')'] ? framework.ToString() : null;
    }

    private static Solution? Defined(Solution loaded, EvaluatedProject[] reached)
    {
        var other = loaded;

        foreach (var project in loaded.Projects)
        {
            if (Swapped(project) is { } swapped)
                other = With(other, project, Array.Find(reached, known => known.Project.Id == project.Id) is { } evaluated ? Symbols(evaluated) : swapped);
        }

        return ReferenceEquals(other, loaded) ? null : other;
    }

    private static string[]? Swapped(Project project) => OtherBuild.Symbols([.. project.ParseOptions?.PreprocessorSymbolNames ?? []]);

    private static IEnumerable<Project> Reached(Solution loaded, DocumentId[] documents)
    {
        var graph = loaded.GetProjectDependencyGraph();

        return documents
            .SelectMany(id => loaded.GetDocumentIdsWithFilePath(loaded.GetDocument(id)?.FilePath))
            .Select(static id => id.ProjectId)
            .Distinct()
            .SelectMany(id => graph.GetProjectsThatThisProjectTransitivelyDependsOn(id).Prepend(id))
            .Distinct()
            .Select(loaded.GetProject)
            .OfType<Project>()
            .Where(static project => project.FilePath is { Length: > 0 } && Swapped(project) is not null);
    }

    private static ProjectBuild[] Builds(Project project, LoadAxes axes)
    {
        var path = project.FilePath ?? string.Empty;
        var loaded = axes.Properties();

        if (Framework(project.Name, path) is { } framework)
            loaded["TargetFramework"] = framework;

        var other = new Dictionary<string, string>(loaded, StringComparer.Ordinal)
        {
            ["Configuration"] = project.ParseOptions?.PreprocessorSymbolNames.Contains("DEBUG", StringComparer.Ordinal) is true ? "Release" : "Debug",
        };

        return [new(path, loaded), new(path, other)];
    }
}
