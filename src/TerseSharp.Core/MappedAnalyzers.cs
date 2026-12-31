using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TerseSharp.Core;

public static class MappedAnalyzers
{
    private static readonly ConditionalWeakTable<Assembly, string> Locations = [];

    public static string[] Of(Solution solution, string root)
    {
        string[] inside = [.. AppDomain.CurrentDomain.GetAssemblies().Select(Located).Where(location => location.Length > 0 && PathBoundary.Contains(root, location))];

        return inside is [] ? [] : Referenced(solution, inside);
    }

    private static string[] Referenced(Solution solution, string[] inside)
    {
        var paths = solution.Projects
            .SelectMany(static project => project.AnalyzerReferences)
            .OfType<AnalyzerFileReference>()
            .Select(static reference => reference.FullPath)
            .Where(static path => path is { Length: > 0 })
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var full = paths.Select(Path.GetFullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string[] mapped = [.. inside.Where(full.Contains)];

        Array.Sort(mapped, StringComparer.Ordinal);

        return mapped;
    }

    private static string Located(Assembly assembly) => Locations.GetValue(assembly, static loaded => Location(loaded) ?? string.Empty);

    private static string? Location(Assembly assembly)
    {
        try
        {
            return assembly.IsDynamic ? null : assembly.Location;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }
}
