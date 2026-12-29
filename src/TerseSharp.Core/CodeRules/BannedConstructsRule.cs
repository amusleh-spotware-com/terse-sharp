using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class BannedConstructsRule
{
    public static ImmutableArray<ConstructShape> Shapes { get; } =
    [
        .. SyntaxConstructs.Shapes,
        .. UnsafeConstructs.Shapes,
        .. StateConstructs.Shapes,
        .. ParameterConstructs.Shapes,
        .. SignatureConstructs.Shapes,
        .. FileConstructs.Shapes,
    ];

    public static ImmutableArray<CodeRule> Rules { get; } = [.. Shapes.Select(static shape => shape.Rule)];
}
