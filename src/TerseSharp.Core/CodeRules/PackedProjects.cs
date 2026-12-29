using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.CodeRules;

internal static class PackedProjects
{
    private static readonly ConditionalWeakTable<Workspace, ConcurrentDictionary<string, bool>> Known = [];

    public static bool Packs(Project? project) =>
        project is { FilePath: { Length: > 0 } path }
        && Known.GetValue(project.Solution.Workspace, static _ => new(StringComparer.Ordinal)).GetOrAdd(path, PackageProperties.AreDeclared);
}
