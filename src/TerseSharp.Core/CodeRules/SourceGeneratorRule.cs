using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class SourceGeneratorRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        .. GeneratorModels.Rules,
        .. GeneratorPipelines.Rules,
        .. GeneratorTypes.Rules,
        .. GeneratorOutputs.Rules,
        .. GeneratorBodies.Rules,
    ];
}
