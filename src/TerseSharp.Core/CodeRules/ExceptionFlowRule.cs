using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class ExceptionFlowRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        .. TryFormShape.Rules,
        .. CaughtThrowShape.Rules,
        .. SwallowedCallShape.Rules,
        .. DisposeFinallyShape.Rules,
    ];
}
