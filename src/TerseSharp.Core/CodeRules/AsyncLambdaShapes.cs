using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AsyncLambdaShapes
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.AsyncShape, [SyntaxKind.SimpleLambdaExpression, SyntaxKind.ParenthesizedLambdaExpression, SyntaxKind.AnonymousMethodExpression], VoidLambda),
        new(PolicyRule.AsyncShape, [SyntaxKind.InvocationExpression], NestedTask),
    ];

    private static ImmutableArray<RuleHit> VoidLambda(SyntaxNode node, RuleContext context)
    {
        if (node is not AnonymousFunctionExpressionSyntax lambda || !AsyncScope.IsAsync(lambda))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        if (context.ConvertedTypeOf(lambda) is not INamedTypeSymbol { DelegateInvokeMethod: { ReturnsVoid: true } invoke } target)
            return [];

        return IsHandler(invoke) || IsSubscription(lambda, context)
            ? []
            : [new(string.Create(CultureInfo.InvariantCulture, $"gives an async lambda to {target.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)}, which returns void"), FixOf(lambda, context))];
    }

    private static bool IsHandler(IMethodSymbol invoke) =>
        invoke.Parameters is [{ Type.SpecialType: SpecialType.System_Object }, { Type: var arguments }] && RuleGuards.IsOrDerivesFrom(arguments, "System.EventArgs");

    private static bool IsSubscription(AnonymousFunctionExpressionSyntax lambda, RuleContext context) =>
        lambda.Parent is AssignmentExpressionSyntax assignment
            && assignment.IsKind(SyntaxKind.AddAssignmentExpression)
            && context.SymbolOf(assignment.Left) is IEventSymbol;

    private static string FixOf(AnonymousFunctionExpressionSyntax lambda, RuleContext context)
    {
        var called = lambda.Parent is ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax call } ? context.SymbolOf(call) : null;

        return called switch
        {
            { Name: "ForEach", ContainingType.Name: "Parallel" } when context.Resolves("System.Threading.Tasks.Parallel", "ForEachAsync") => "await Parallel.ForEachAsync with this body",
            { Name: "ForEach", ContainingType.Name: "List" } => "write a foreach loop and await in its body",
            _ => "pass a delegate that returns Task, such as Func<Task>",
        };
    }

    private static ImmutableArray<RuleHit> NestedTask(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || CallSyntax.NameOf(call.Expression) is not "StartNew")
            return [];

        if (context.Model is not null && !(IsNested(context.TypeOf(call)) && LosesInner(call, context)))
            return [];

        return [new("waits only for the start of the async work given to StartNew", "use Task.Run, which waits for the async work itself")];
    }

    private static bool IsNested(ITypeSymbol? type) => TaskTypes.IsTask(type) && TaskTypes.IsTask(TaskTypes.ResultOf(type));

    private static bool LosesInner(InvocationExpressionSyntax call, RuleContext context) =>
        call.Parent is AwaitExpressionSyntax { Parent: ExpressionStatementSyntax }
            || (context.ConvertedTypeOf(call) is INamedTypeSymbol { IsGenericType: false } converted && TaskTypes.IsTask(converted));
}
