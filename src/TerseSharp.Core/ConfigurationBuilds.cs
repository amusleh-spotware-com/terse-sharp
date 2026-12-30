using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class ConfigurationBuilds
{
    private const string Configuration = "Configuration";
    private const string Debug = "Debug";
    private const string Release = "Release";

    internal static readonly TimeSpan Budget = TimeSpan.FromSeconds(5);

    public static string[] Defines(Project project) => [.. project.ParseOptions?.PreprocessorSymbolNames ?? []];

    public static ProjectBuild[] Both(Project project, LoadAxes axes)
    {
        var path = project.FilePath ?? string.Empty;
        var loaded = axes.Properties();

        if (OtherConfiguration.Framework(project.Name, path) is { } framework)
            loaded["TargetFramework"] = framework;

        var other = new Dictionary<string, string>(loaded, StringComparer.Ordinal)
        {
            [Configuration] = Opposite(loaded.GetValueOrDefault(Configuration), Defines(project)),
        };

        return [new(path, loaded), new(path, other)];
    }

    public static bool AreKnown(Project project, LoadAxes axes) =>
        Array.TrueForAll(Both(project, axes), static build => KnownBuilds.Find(build) is not null);

    public static async Task<string[][]?> LinkedAsync(List<Project> projects, LoadAxes axes, TimeSpan limit, CancellationToken cancellationToken)
    {
        if (projects is [])
            return [];

        if (limit <= TimeSpan.Zero && !projects.TrueForAll(project => AreKnown(project, axes)))
            return null;

        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        ProjectBuild[] builds = [.. projects.SelectMany(project => Both(project, axes))];

        budget.CancelAfter(limit);

        try
        {
            var evaluated = await Task.Run(() => DefinedConstants.Evaluate(builds, budget.Token), budget.Token).ConfigureAwait(false);

            return evaluated is null ? null : [.. evaluated.Chunk(2).Select(static pair => pair.SelectMany(static build => build.Files).Distinct(PathBoundary.Comparer).Where(File.Exists).ToArray())];
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    internal static string Opposite(string? loaded, string[] defines) => loaded switch
    {
        null => defines.Contains("RELEASE", StringComparer.Ordinal) ? Debug : Release,
        _ => loaded.Equals(Debug, StringComparison.OrdinalIgnoreCase) ? Release : Debug,
    };
}
