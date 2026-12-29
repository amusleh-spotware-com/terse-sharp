using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class FunctionalCoreRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        .. ImpureCalls.Rules,
        .. SharedReads.Rules,
        .. ValuelessMethods.Rules,
        .. CoreWrites.Rules,
        .. CoreDeclarations.Rules,
        .. SecondAssignments.Rules,
    ];
}
