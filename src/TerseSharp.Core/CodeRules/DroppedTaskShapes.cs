using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class DroppedTaskShapes
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.AsyncShape, [SyntaxKind.ExpressionStatement, SyntaxKind.ArrowExpressionClause], Dropped)];

    private static ImmutableArray<RuleHit> Dropped(SyntaxNode node, RuleContext context)
    {
        if (DroppedCall.ValueOf(node) is not { } dropped || dropped is not (InvocationExpressionSyntax or ConditionalAccessExpressionSyntax) || !IsInSynchronousCode(node))
            return [];

        if (context.Model is not null && (!TaskTypes.IsWork(context.TypeOf(dropped)) || IsMeant(dropped, context)))
            return [];

        var shown = RuleGuards.Shown(dropped);

        return [new("drops the task of " + shown, string.Create(CultureInfo.InvariantCulture, $"return or await it, or write _ = {shown} when nothing waits for it"))];
    }

    private static bool IsInSynchronousCode(SyntaxNode node) =>
        AsyncScope.FunctionOf(node) is { } function and not GlobalStatementSyntax && !AsyncScope.IsAsync(function);

    private static bool IsMeant(ExpressionSyntax expression, RuleContext context) =>
        expression is InvocationExpressionSyntax call && (IsPassedThrough(call, context) || IsCheckedCall(call));

    private static bool IsCheckedCall(InvocationExpressionSyntax call) =>
        CallSyntax.ReceiverOf(call.Expression) is InvocationExpressionSyntax receiver
            && CallSyntax.NameOf(receiver.Expression) is "Received" or "ReceivedWithAnyArgs" or "DidNotReceive" or "DidNotReceiveWithAnyArgs";

    private static bool IsPassedThrough(InvocationExpressionSyntax call, RuleContext context) =>
        CallSyntax.NameOf(call.Expression) is "ContinueWith" || context.SymbolOf(call) is IMethodSymbol { OriginalDefinition.ReturnType: ITypeParameterSymbol };
}
