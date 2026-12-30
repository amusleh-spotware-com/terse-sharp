using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.Impact;

internal static class NewSpaces
{
    public static async Task<string[]> NamedAsync(EditedProject[] projects, HashSet<string> spaces, CancellationToken cancellationToken)
    {
        HashSet<string> names = [with(StringComparer.Ordinal)];

        foreach (var project in spaces.Count is 0 ? [] : projects)
        {
            var before = await project.Before.CompiledAsync(cancellationToken).ConfigureAwait(false);
            var after = await project.After.CompiledAsync(cancellationToken).ConfigureAwait(false);

            foreach (var space in spaces)
                names.UnionWith(Missing(before, space).Concat(Missing(after, space)));
        }

        return [.. names];
    }

    private static IEnumerable<string> Missing(Compilation? compilation, string space)
    {
        var found = compilation?.GlobalNamespace;

        foreach (var segment in space.Split('.', StringSplitOptions.TrimEntries))
        {
            found = found?.GetNamespaceMembers().FirstOrDefault(member => string.Equals(member.Name, segment, StringComparison.Ordinal));

            if (found is null)
                yield return segment;
        }
    }
}
