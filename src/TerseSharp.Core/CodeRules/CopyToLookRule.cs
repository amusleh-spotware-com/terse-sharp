using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class CopyToLookRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        CopiedTextShape.Rule,
        .. SplitShapes.Rules,
        SplitLoopShape.Rule,
        TextKeyShape.Rule,
        DigitTestShape.Rule,
        WhiteSpaceScanShape.Rule,
    ];
}
