using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class IgnoredOrWrongValueRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        .. DroppedResults.Rules,
        .. LostPrecision.Rules,
        .. LoopChanges.Rules,
        .. MisreadComparisons.Rules,
        .. MisreadCalls.Rules,
    ];
}
