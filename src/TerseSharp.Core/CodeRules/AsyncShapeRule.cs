using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class AsyncShapeRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        .. AsyncLambdaShapes.Rules,
        .. TaskLifetimeShapes.Rules,
        .. NullTaskShapes.Rules,
        .. TaskCreationShapes.Rules,
        .. DroppedTaskShapes.Rules,
    ];
}
