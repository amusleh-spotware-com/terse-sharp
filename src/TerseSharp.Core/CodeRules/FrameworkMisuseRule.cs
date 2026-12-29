using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class FrameworkMisuseRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        .. LoggedCatches.Rules,
        .. SecondContainers.Rules,
        .. SharedContexts.Rules,
        .. SaveLoops.Rules,
        .. QueryCopies.Rules,
        .. ProcessWaits.Rules,
    ];
}
