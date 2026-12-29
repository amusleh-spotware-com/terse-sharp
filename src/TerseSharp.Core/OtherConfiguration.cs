using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core;

internal static class OtherConfiguration
{
    public static async Task<Solution?> OfAsync(Solution loaded, LoadAxes axes, InactiveSite[] sites, CancellationToken cancellationToken)
    {
        Project[] reached = [.. Reached(loaded, sites)];
        ProjectBuild[] builds = [.. reached.SelectMany(project => Builds(project, axes))];
        var constants = builds is [] ? [] : await Task.Run(() => DefinedConstants.Evaluate(builds), cancellationToken).ConfigureAwait(false);

        return constants is null ? null : Defined(loaded, reached, constants);
    }

    internal static string[] Merged(string[] swapped, string[] loaded, string[] other) =>
        [.. swapped.Except(loaded.Except(other, StringComparer.Ordinal), StringComparer.Ordinal).Union(other, StringComparer.Ordinal)];

    internal static string? Framework(ReadOnlySpan<char> name, ReadOnlySpan<char> path)
    {
        var stem = Path.GetFileNameWithoutExtension(path);

        return name.StartsWith(stem, StringComparison.Ordinal) && name[stem.Length..] is ['(', .. var framework, ')'] ? framework.ToString() : null;
    }

    private static Solution? Defined(Solution loaded, Project[] reached, string[][] constants)
    {
        var other = loaded;

        foreach (var project in loaded.Projects)
        {
            var index = Array.FindIndex(reached, known => known.Id == project.Id);

            if (project.ParseOptions is CSharpParseOptions options && Swapped(project) is { } swapped)
                other = other.WithProjectParseOptions(project.Id, options.WithPreprocessorSymbols(index < 0 ? swapped : Merged(swapped, constants[index * 2], constants[(index * 2) + 1])));
        }

        return ReferenceEquals(other, loaded) ? null : other;
    }

    private static string[]? Swapped(Project project) => OtherBuild.Symbols([.. project.ParseOptions?.PreprocessorSymbolNames ?? []]);

    private static IEnumerable<Project> Reached(Solution loaded, InactiveSite[] sites)
    {
        var graph = loaded.GetProjectDependencyGraph();

        return sites
            .SelectMany(site => loaded.GetDocumentIdsWithFilePath(loaded.GetDocument(site.Document)?.FilePath))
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
