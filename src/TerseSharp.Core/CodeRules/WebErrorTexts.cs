using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class WebErrorTexts
{
    private static readonly FrozenSet<string> Answers = FrozenSet.Create(
        StringComparer.Ordinal,
        "Ok", "BadRequest", "NotFound", "Conflict", "UnprocessableEntity", "InternalServerError", "StatusCode", "Problem", "Content", "Json", "Text", "WriteAsync", "WriteAsJsonAsync");

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.WebSecurity, [SyntaxKind.InvocationExpression, SyntaxKind.SimpleMemberAccessExpression], Judge),
    ];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (ErrorOf(node) is not { } error || AnswerOf(node) is not { } answer)
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return RuleGuards.IsOrDerivesFrom(context.TypeOf(error), ExceptionSyntax.Root) && context.SymbolOf(answer) is IMethodSymbol sent && IsSent(sent)
            ? [new("sends the stack trace of " + RuleGuards.Shown(error) + " to the caller", "log " + RuleGuards.Shown(error) + " and answer Problem() with no detail from it")]
            : [];
    }

    private static ExpressionSyntax? ErrorOf(SyntaxNode node) => node switch
    {
        InvocationExpressionSyntax { ArgumentList.Arguments.Count: 0, Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ToString", Expression: var error } } => error,
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: "StackTrace", Expression: var error } => error,
        _ => null,
    };

    private static InvocationExpressionSyntax? AnswerOf(SyntaxNode node) =>
        node.Ancestors().FirstOrDefault(static outer => outer is InvocationExpressionSyntax or StatementSyntax or AnonymousFunctionExpressionSyntax) is InvocationExpressionSyntax answer && Answers.Contains(CallSyntax.NameOf(answer.Expression))
            ? answer
            : null;

    private static bool IsSent(IMethodSymbol answer) => answer.ContainingNamespace.ToDisplayString().StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal)
        && (AspNetTypes.IsResult(answer.ReturnType) || answer.Name.StartsWith("Write", StringComparison.Ordinal));
}
