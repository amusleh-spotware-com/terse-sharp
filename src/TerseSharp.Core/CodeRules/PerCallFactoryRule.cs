using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class PerCallFactoryRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        BuiltPerCallShape.Rule,
        WebOptionsShape.Rule,
        CapturingFactoryShape.Rule,
        StopwatchShape.Rule,
        UnsizedListShape.Rule,
    ];
}
