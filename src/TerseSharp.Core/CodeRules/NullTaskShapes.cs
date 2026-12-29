using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class NullTaskShapes
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.AsyncShape, [SyntaxKind.ReturnStatement, SyntaxKind.ArrowExpressionClause], ReturnedNull),
        new(PolicyRule.AsyncShape, [SyntaxKind.AwaitExpression], AwaitedNull),
    ];

    private static ImmutableArray<RuleHit> ReturnedNull(SyntaxNode node, RuleContext context)
    {
        var function = AsyncScope.FunctionOf(node);

        if (!IsNull(ReturnedBy(node)) || AsyncScope.IsAsync(function))
            return [];

        if (context.Model is null)
            return MayReturnTask(function) ? [CallSyntax.Candidate] : [];

        return PromisedBy(function, context) is { NullableAnnotation: not NullableAnnotation.Annotated } promised && TaskTypes.IsTask(promised)
            ? [new((AsyncScope.NameOf(function) ?? "the lambda") + " returns null instead of a task", CompletedForm(promised, context))]
            : [];
    }

    private static ExpressionSyntax? ReturnedBy(SyntaxNode node) => node switch
    {
        ReturnStatementSyntax statement => statement.Expression,
        ArrowExpressionClauseSyntax arrow => arrow.Expression,
        _ => null,
    };

    private static bool IsNull(ExpressionSyntax? expression) => expression is PostfixUnaryExpressionSyntax certain
        ? IsNull(certain.Operand)
        : expression is LiteralExpressionSyntax && (expression.IsKind(SyntaxKind.NullLiteralExpression) || expression.IsKind(SyntaxKind.DefaultLiteralExpression));

    private static bool MayReturnTask(SyntaxNode? function) => function switch
    {
        MethodDeclarationSyntax method => MentionsTask(method.ReturnType),
        LocalFunctionStatementSyntax local => MentionsTask(local.ReturnType),
        _ => function is AnonymousFunctionExpressionSyntax,
    };

    private static bool MentionsTask(TypeSyntax type) => type.ToString().Contains(nameof(Task), StringComparison.Ordinal);

    private static ITypeSymbol? PromisedBy(SyntaxNode? function, RuleContext context) => function switch
    {
        AnonymousFunctionExpressionSyntax lambda => (context.SymbolOf(lambda) as IMethodSymbol)?.ReturnType,
        MethodDeclarationSyntax or LocalFunctionStatementSyntax => (context.DeclaredBy(function) as IMethodSymbol)?.ReturnType,
        _ => null,
    };

    private static string CompletedForm(ITypeSymbol promised, RuleContext context)
    {
        if (TaskTypes.ResultOf(promised) is { } result)
            return "return Task.FromResult with a value of type " + result.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);

        return HasCompletedTask(context) ? "return Task.CompletedTask" : "return Task.FromResult(0)";
    }

    private static bool HasCompletedTask(RuleContext context) => context.Resolves("System.Threading.Tasks.Task", nameof(Task.CompletedTask));

    private static ImmutableArray<RuleHit> AwaitedNull(SyntaxNode node, RuleContext context)
    {
        if (node is not AwaitExpressionSyntax { Expression: ConditionalAccessExpressionSyntax access })
            return [];

        var type = context.TypeOf(access);

        if (context.Model is not null && !TaskTypes.IsTask(type))
            return [];

        var tested = RuleGuards.Shown(access.Expression);
        var fix = TaskTypes.ResultOf(type) is null && HasCompletedTask(context)
            ? string.Create(CultureInfo.InvariantCulture, $"await ({RuleGuards.Shown(access)} ?? Task.CompletedTask)")
            : string.Create(CultureInfo.InvariantCulture, $"test {tested} for null first, then await");

        return [new(string.Create(CultureInfo.InvariantCulture, $"awaits null when {tested} is null"), fix)];
    }
}
