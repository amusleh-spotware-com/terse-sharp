using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal readonly record struct KeyTest(LambdaParts Lambda, MemberAccessExpressionSyntax Key, ExpressionSyntax Wanted, string Comparer)
{
    private const string Comparison = nameof(StringComparison) + ".";

    public string Selector => Lambda.Parameter + " => " + RuleGuards.Shown(Key) + Comparer;

    public static KeyTest? From(ExpressionSyntax predicate) => LambdaParts.From(predicate) switch
    {
        { Body: BinaryExpressionSyntax { RawKind: (int)SyntaxKind.EqualsExpression } test } lambda => Between(lambda, test.Left, test.Right, ""),
        { Body: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: nameof(string.Equals), Expression: PredefinedTypeSyntax }, ArgumentList.Arguments: [var left, var right, var comparison] } } lambda
            when RuleGuards.Shown(comparison) is var named && named.StartsWith(Comparison, StringComparison.Ordinal) =>
            Between(lambda, left.Expression, right.Expression, string.Concat(", " + nameof(StringComparer) + ".", named.AsSpan(Comparison.Length))),
        _ => null,
    };

    private static KeyTest? Between(LambdaParts lambda, ExpressionSyntax left, ExpressionSyntax right, string comparer) => (IsKey(lambda, left), IsKey(lambda, right)) switch
    {
        (true, false) when !Mentions(lambda, right) => new(lambda, (MemberAccessExpressionSyntax)left, right, comparer),
        (false, true) when !Mentions(lambda, left) => new(lambda, (MemberAccessExpressionSyntax)right, left, comparer),
        _ => null,
    };

    private static bool IsKey(LambdaParts lambda, ExpressionSyntax side) => side is MemberAccessExpressionSyntax access && lambda.IsItem(access.Expression);

    private static bool Mentions(LambdaParts lambda, ExpressionSyntax side) => side.DescendantNodesAndSelf().OfType<ExpressionSyntax>().Any(lambda.IsItem);
}
