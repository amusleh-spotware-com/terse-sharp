using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class ConfigurationBuilds
{
    private const string Configuration = "Configuration";
    private const string Debug = "Debug";
    private const string Release = "Release";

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

    public static async Task<string[]> LinkedAsync(Project project, LoadAxes axes, CancellationToken cancellationToken)
    {
        var builds = Both(project, axes);
        var evaluated = await Task.Run(() => DefinedConstants.Evaluate(builds, cancellationToken), cancellationToken).ConfigureAwait(false);

        return [.. (evaluated ?? []).SelectMany(static build => build.Files).Where(File.Exists)];
    }

    internal static string Opposite(string? loaded, string[] defines) => loaded switch
    {
        null => defines.Contains("RELEASE", StringComparer.Ordinal) ? Debug : Release,
        _ => loaded.Equals(Debug, StringComparison.OrdinalIgnoreCase) ? Release : Debug,
    };
}
