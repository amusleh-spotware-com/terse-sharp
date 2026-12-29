using System.Collections.Immutable;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core.CodeRules;

internal static class BranchShapeRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.BranchShape, [SyntaxKind.IfStatement], IfLadderShape.Judge),
        new(PolicyRule.BranchShape, [SyntaxKind.IfStatement], BoolReturnShape.Judge),
        new(PolicyRule.BranchShape, [SyntaxKind.ConditionalExpression], NestedConditionalShape.Judge),
        new(PolicyRule.BranchShape, [SyntaxKind.LogicalAndExpression], PairedTestShape.Judge),
    ];
}
