using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LateNullChecks
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SuspiciousCode, [SyntaxKind.IfStatement], TestedLate),
    ];

    private static ImmutableArray<RuleHit> TestedLate(SyntaxNode node, RuleContext context)
    {
        if (node is not IfStatementSyntax test || ValueShapes.NullTested(Leading(test.Condition)) is not IdentifierNameSyntax name)
            return [];

        if (Preceding(test) is not { } before || LocalOrigins.IsWritten(before, name))
            return [];

        var use = before.DescendantNodes(IsAlwaysRun)
            .OfType<MemberAccessExpressionSyntax>()
            .FirstOrDefault(access => ValueShapes.Same(access.Expression, name) && Dereferences(access, context));

        return use is null
            ? []
            : [new(RuleGuards.Shown(use) + " is used before this null test", "test " + RuleGuards.Shown(name) + " before the line above, or drop the test")];
    }

    private static StatementSyntax? Preceding(IfStatementSyntax test) =>
        ValueShapes.Previous(test) is { } before and (ExpressionStatementSyntax or LocalDeclarationStatementSyntax) ? before : null;

    private static ExpressionSyntax Leading(ExpressionSyntax condition)
    {
        var first = ValueShapes.Bare(condition);

        while (first.Kind() is SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression)
            first = ValueShapes.Bare(((BinaryExpressionSyntax)first).Left);

        return first;
    }

    private static bool IsAlwaysRun(SyntaxNode node) => node switch
    {
        AnonymousFunctionExpressionSyntax or ConditionalExpressionSyntax or ConditionalAccessExpressionSyntax or SwitchExpressionSyntax => false,
        InvocationExpressionSyntax call => ValueShapes.CalledName(call) is not "nameof",
        _ => node.Kind() is not (SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression or SyntaxKind.CoalesceExpression or SyntaxKind.CoalesceAssignmentExpression),
    };

    private static bool Dereferences(MemberAccessExpressionSyntax access, RuleContext context) =>
        context.Model is null || (IsLocalReference(access.Expression, context) && IsInstance(context.SymbolOf(access)));

    private static bool IsLocalReference(ExpressionSyntax value, RuleContext context) =>
        context.SymbolOf(value) is ILocalSymbol or IParameterSymbol && context.TypeOf(value) is { IsReferenceType: true } type && !RuleGuards.HasOwnEquality(type);

    private static bool IsInstance(ISymbol? member) =>
        member is { IsStatic: false, ContainingType: { IsStatic: false, ContainingType: null or { IsStatic: false } } } and not IMethodSymbol { IsExtensionMethod: true };
}
