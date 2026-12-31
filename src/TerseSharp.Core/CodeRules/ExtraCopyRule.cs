using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class ExtraCopyRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        LoopConcatenation.Rule,
        LoopRewriteShape.Rule,
        AppendShapes.Rule,
        .. EncodedTextShapes.Rules,
        StreamCopyShapes.Rule,
        HexTextShape.Rule,
        Base64TextShape.Rule,
    ];
}
