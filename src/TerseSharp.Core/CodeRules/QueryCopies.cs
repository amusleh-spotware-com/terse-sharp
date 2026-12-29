using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class QueryCopies
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.FrameworkMisuse, [SyntaxKind.InvocationExpression], Filtered),
    ];

    private static ImmutableArray<RuleHit> Filtered(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Where" } access, ArgumentList.Arguments: [{ Expression: LambdaExpressionSyntax test }] } || !TakesOneItem(test))
            return [];

        if (CopyOf(access.Expression) is not { Expression: MemberAccessExpressionSyntax copied } copy)
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return RuleGuards.IsOrDerivesFrom(context.TypeOf(copied.Expression), "System.Linq.IQueryable") && TranslatedTests.IsOne(test, context)
            ? [new(RuleGuards.Shown(copied.Name) + " loads every row before Where picks some", Started(copied) + ".Where(" + RuleGuards.Shown(test) + ")." + copied.Name + RuleGuards.Shown(copy.ArgumentList))]
            : [];
    }

    private static bool TakesOneItem(LambdaExpressionSyntax test) =>
        test is SimpleLambdaExpressionSyntax or ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: 1 };

    private static InvocationExpressionSyntax? CopyOf(ExpressionSyntax source)
    {
        var bare = ValueShapes.Bare(source);
        var made = bare is AwaitExpressionSyntax awaited ? CallSyntax.Unwrapped(awaited.Expression) : bare;

        return made is InvocationExpressionSyntax copy && CallSyntax.NameOf(copy.Expression) is "ToList" or "ToArray" or "ToListAsync" or "ToArrayAsync"
            ? made as InvocationExpressionSyntax
            : null;
    }

    private static string Started(MemberAccessExpressionSyntax copied) =>
        (copied.Name.Identifier.ValueText.EndsWith("Async", StringComparison.Ordinal) ? "await " : "") + RuleGuards.Shown(copied.Expression);
}
