using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class LinqWasteRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        MaterializedShape.Rule,
        .. EagerLoopShapes.Rules,
        .. SortShapes.Rules,
        GroupShape.Rule,
        PairShape.Rule,
        FinishedTaskLoop.Rule,
        LoopSearchShape.Rule,
    ];
}
