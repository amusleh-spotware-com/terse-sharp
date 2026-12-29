using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal readonly record struct WhiteSpaceScan(ExpressionSyntax Text, ExpressionSyntax Index, string Member);

internal static class WhiteSpaceScanShape
{
    public static CodeRule Rule { get; } = new(PolicyRule.CopyToLook, [SyntaxKind.WhileStatement], Judge);

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not WhileStatementSyntax loop || ScanOf(loop) is not { } scan)
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return context.Resolves(SpanMembers.Owner, scan.Member) && SpanFrom(scan, context) is { } span
            ? [new("looks for white space in " + RuleGuards.Shown(scan.Text) + " one character at a time", FixOf(scan, span))]
            : [];
    }

    private static WhiteSpaceScan? ScanOf(WhileStatementSyntax loop)
    {
        if (loop.Condition is not BinaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalAndExpression } both || Tested(both.Right) is not { } character)
            return null;

        var index = character.ArgumentList.Arguments[0].Expression;

        return IsBounded(both.Left, character.Expression, index) && IsStep(loop.Statement, index)
            ? new(character.Expression, index, both.Right is PrefixUnaryExpressionSyntax ? "IndexOfAnyWhiteSpace" : "IndexOfAnyExceptWhiteSpace")
            : null;
    }

    private static ElementAccessExpressionSyntax? Tested(ExpressionSyntax test) => test switch
    {
        PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalNotExpression, Operand: InvocationExpressionSyntax call } => Tested(call),
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: nameof(char.IsWhiteSpace) }, ArgumentList.Arguments: [{ Expression: ElementAccessExpressionSyntax { ArgumentList.Arguments.Count: 1 } character }] } => character,
        _ => null,
    };

    private static bool IsBounded(ExpressionSyntax bound, ExpressionSyntax text, ExpressionSyntax index) =>
        bound is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.LessThanExpression, Right: MemberAccessExpressionSyntax { Name.Identifier.ValueText: nameof(string.Length) } length } test
        && SyntaxFactory.AreEquivalent(test.Left, index)
        && SyntaxFactory.AreEquivalent(length.Expression, text);

    private static bool IsStep(StatementSyntax body, ExpressionSyntax index) => body switch
    {
        BlockSyntax { Statements: [var only] } => IsStep(only, index),
        ExpressionStatementSyntax { Expression: PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.PostIncrementExpression } step } => SyntaxFactory.AreEquivalent(step.Operand, index),
        ExpressionStatementSyntax { Expression: PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.PreIncrementExpression } step } => SyntaxFactory.AreEquivalent(step.Operand, index),
        _ => false,
    };

    private static string? SpanFrom(WhiteSpaceScan scan, RuleContext context) => context.TypeOf(scan.Text) switch
    {
        { SpecialType: SpecialType.System_String } => RuleGuards.Shown(scan.Text) + ".AsSpan(" + RuleGuards.Shown(scan.Index) + ")",
        INamedTypeSymbol { Name: "ReadOnlySpan", TypeArguments: [{ SpecialType: SpecialType.System_Char }] } => RuleGuards.Shown(scan.Text) + "[" + RuleGuards.Shown(scan.Index) + "..]",
        _ => null,
    };

    private static string FixOf(WhiteSpaceScan scan, string span)
    {
        var index = RuleGuards.Shown(scan.Index);

        return "var found = " + span + "." + scan.Member + "(); " + index + " = found < 0 ? " + RuleGuards.Shown(scan.Text) + ".Length : " + index + " + found";
    }
}
