using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class ResourceLimitsRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        .. LimitRemovals.Rules.Select(WebStages.InProduct),
        .. LimitArchives.Rules.Select(WebStages.InProduct),
    ];
}
