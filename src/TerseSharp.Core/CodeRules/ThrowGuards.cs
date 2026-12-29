using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ThrowGuards
{
    private const string NullFailure = "System.ArgumentNullException";
    private const string RangeFailure = "System.ArgumentOutOfRangeException";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ModernApi, [SyntaxKind.IfStatement], NullGuard),
        new(PolicyRule.ModernApi, [SyntaxKind.IfStatement], RangeGuard),
    ];

    private static ImmutableArray<RuleHit> NullGuard(SyntaxNode node, RuleContext context)
    {
        if (node is not IfStatementSyntax { Else: null } guard || Thrown(guard, NullFailure, context) is not { } thrown)
            return [];

        if (NullTested(guard.Condition) is not { } tested || !IsNamed(tested, thrown))
            return [];

        if (context.Model is not null && !(IsPlainReference(context.TypeOf(tested)) && context.Resolves(NullFailure, "ThrowIfNull")))
            return [];

        return [ByHand(tested, RuleGuards.Shown(thrown.Type) + ".ThrowIfNull(" + RuleGuards.Shown(tested) + ")")];
    }

    private static ImmutableArray<RuleHit> RangeGuard(SyntaxNode node, RuleContext context)
    {
        if (node is not IfStatementSyntax { Else: null } guard || Thrown(guard, RangeFailure, context) is not { } thrown)
            return [];

        var tests = RangeTest.Read(guard.Condition);

        if (tests.IsEmpty || !tests.All(test => test.Helper.Length > 0 && IsNamed(test.Value, thrown)))
            return [];

        if (context.Model is not null && !tests.All(test => test.IsWhole(context) && context.Resolves(RangeFailure, test.Helper)))
            return [];

        return [ByHand(tests[0].Value, string.Join("; ", tests.Select(test => RuleGuards.Shown(thrown.Type) + "." + test.Helper + "(" + test.Arguments + ")")))];
    }

    private static bool IsPlainReference(ITypeSymbol? type) => type is { IsReferenceType: true } && !RuleGuards.HasOwnEquality(type);

    private static RuleHit ByHand(ExpressionSyntax value, string helper) => new("guards " + RuleGuards.Shown(value) + " by hand", helper);

    private static ObjectCreationExpressionSyntax? Thrown(IfStatementSyntax guard, string failure, RuleContext context)
    {
        var statement = guard.Statement is BlockSyntax { Statements: [var only] } ? only : guard.Statement;

        return statement is ThrowStatementSyntax { Expression: ObjectCreationExpressionSyntax { Initializer: null } thrown } && ExceptionSyntax.Names(thrown.Type, failure, context)
            ? thrown
            : null;
    }

    private static IdentifierNameSyntax? NullTested(ExpressionSyntax condition) =>
        condition.IsKind(SyntaxKind.EqualsExpression) || condition is IsPatternExpressionSyntax { Pattern: ConstantPatternSyntax }
            ? ValueShapes.NullTested(condition) as IdentifierNameSyntax
            : null;

    private static bool IsNamed(ExpressionSyntax value, ObjectCreationExpressionSyntax thrown) =>
        value is IdentifierNameSyntax tested
        && thrown.ArgumentList?.Arguments is [{ Expression: var named }]
        && string.Equals(NameIn(named), tested.Identifier.ValueText, StringComparison.Ordinal);

    private static string? NameIn(ExpressionSyntax named) => named switch
    {
        InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" }, ArgumentList.Arguments: [{ Expression: IdentifierNameSyntax name }] } => name.Identifier.ValueText,
        LiteralExpressionSyntax text when text.IsKind(SyntaxKind.StringLiteralExpression) => text.Token.ValueText,
        _ => null,
    };
}
