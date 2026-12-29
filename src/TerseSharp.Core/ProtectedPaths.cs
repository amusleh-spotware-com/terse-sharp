using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.Core;

internal static class ProtectedPaths
{
    private static readonly ConcurrentDictionary<string, PolicyOverride> Compiled = new(StringComparer.Ordinal);

    public static PolicyFinding[] Findings(IEnumerable<string> paths, PolicyOptions options) => options.Bans.Paths.IsEmpty || !options.Enabled
        ? []
        : [.. paths.Distinct(StringComparer.OrdinalIgnoreCase).Select(path => Finding(path, options)).OfType<PolicyFinding>()];

    public static async Task<PolicyFinding[]> FindingsAsync(PolicyTarget before, PolicyTarget after, PolicyOptions options, CancellationToken cancellationToken)
    {
        if (options.Bans.Paths.IsEmpty)
            return [];

        List<string> touched = [];

        foreach (var id in after.Changed)
        {
            var (old, current) = (before.Solution.GetDocument(id), after.Solution.GetDocument(id));

            if (!await IsSameAsync(old, current, cancellationToken).ConfigureAwait(false))
                touched.AddRange(new[] { old?.FilePath, current?.FilePath }.OfType<string>().Select(path => PositionFormat.Relative(after.Root, path)));
        }

        return Findings(touched, options);
    }

    private static async Task<bool> IsSameAsync(Document? before, Document? after, CancellationToken cancellationToken) =>
        before is not null && after is not null
        && string.Equals(before.FilePath, after.FilePath, StringComparison.Ordinal)
        && (await before.GetTextAsync(cancellationToken).ConfigureAwait(false)).ContentEquals(await after.GetTextAsync(cancellationToken).ConfigureAwait(false));

    private static PolicyFinding? Finding(string path, PolicyOptions options)
    {
        if (Guarding(path, options) is not { } entry)
            return null;

        var scope = PolicyScope.For(options, path);
        var action = BanVerdict.Capped(entry.Action, PolicyRule.ProtectedPaths, scope.Options);

        return action is PolicyAction.Off
            ? null
            : new(PolicyRule.ProtectedPaths, action, path, 1, 1, "<file>", "changes a file under " + entry.Id + ", which bans.paths protects", "", "")
            {
                Fix = entry.Message,
                Override = scope.Match?.Label(PolicyRule.ProtectedPaths),
            };
    }

    private static BannedApi? Guarding(string path, PolicyOptions options)
    {
        BannedApi? closest = null;
        var specificity = -1;

        foreach (var entry in options.Bans.Paths)
        {
            if (entry.Scope.Covers(path) && Globbed(entry.Id).Match(path) is { } match && match.Specificity >= specificity)
                (closest, specificity) = (entry, match.Specificity);
        }

        return closest;
    }

    private static PolicyOverride Globbed(string glob) => Compiled.GetOrAdd(glob, static asked => new PolicyOverride([asked], []));
}
