using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace TerseSharp.Core.CodeRules;

internal static class UnityAwaitables
{
    private const string Awaitable = "UnityEngine.Awaitable";
    private const string OwnToken = "destroyCancellationToken";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.Unity, [SyntaxKind.AwaitExpression], Repeated),
        new(PolicyRule.Unity, [SyntaxKind.AwaitExpression], Outliving),
    ];

    private static ImmutableArray<RuleHit> Repeated(SyntaxNode node, RuleContext context)
    {
        if (node is not AwaitExpressionSyntax { Expression: IdentifierNameSyntax name } awaited || !IsAwaitedBefore(awaited, name) || LocalOrigins.DeclaredOnce(name) is null)
            return [];

        var shown = name.Identifier.ValueText;

        return context.Model is null || IsAwaitable(context.TypeOf(name))
            ? [new(shown + " is awaited twice, and Unity reuses an Awaitable after the first await", "await " + shown + " once and keep its result, or start another Awaitable")]
            : [];
    }

    private static bool IsAwaitedBefore(AwaitExpressionSyntax awaited, IdentifierNameSyntax name) => AsyncScope.FunctionOf(awaited)?
        .DescendantNodes()
        .OfType<AwaitExpressionSyntax>()
        .TakeWhile(first => first != awaited)
        .Any(first => ValueShapes.Same(first.Expression, name) && AlwaysRunsBefore(first, awaited)) is true;

    private static bool AlwaysRunsBefore(AwaitExpressionSyntax first, AwaitExpressionSyntax awaited) =>
        first.Parent is ExpressionStatementSyntax or EqualsValueClauseSyntax or AssignmentExpressionSyntax
        && first.FirstAncestorOrSelf<StatementSyntax>() is { Parent: BlockSyntax block }
        && block.Span.Contains(awaited.Span);

    private static bool IsAwaitable(ITypeSymbol? type) => RuleGuards.IsNamed(type, Awaitable) || RuleGuards.IsNamed(type, Awaitable + "`1");

    private static ImmutableArray<RuleHit> Outliving(SyntaxNode node, RuleContext context)
    {
        if (node is not AwaitExpressionSyntax awaited || CallSyntax.Unwrapped(awaited.Expression) is not InvocationExpressionSyntax call || EndsItself(AsyncScope.FunctionOf(awaited)))
            return [];

        if (context.Model is null)
            return TypeFacts.Candidate;

        return UnityTypes.IsBehaviour(UnityTypes.Owner(call, context)) && LeavesTokenOut(call, context) && TokenReach.From(call, context) is OwnToken
            ? [new(CallSyntax.TextOf(call.Expression) + " goes on after this object is destroyed", "add the argument " + OwnToken) { Advisory = true }]
            : [];
    }

    private static bool EndsItself(SyntaxNode? function) => function?.DescendantNodes().Any(static part => part switch
    {
        ThisExpressionSyntax => part.Parent is BinaryExpressionSyntax or PrefixUnaryExpressionSyntax or IsPatternExpressionSyntax,
        MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText is "IsCancellationRequested" or "ThrowIfCancellationRequested",
        _ => false,
    }) is true;

    private static bool LeavesTokenOut(InvocationExpressionSyntax call, RuleContext context)
    {
        if (context.Model?.GetOperation(call, context.Token) is not IInvocationOperation { TargetMethod: var method } operation)
            return false;

        return IsAwaitable(method.ReturnType)
            ? operation.Arguments.Any(static argument => argument.ArgumentKind is ArgumentKind.DefaultValue && TaskTypes.IsToken(argument.Parameter?.Type))
            : method is { Name: "Delay", Parameters.Length: 1 } && TaskTypes.IsTask(method.ContainingType);
    }
}
