using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class DroppedTaskShapes
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.AsyncShape, [SyntaxKind.ExpressionStatement], Dropped)];

    private static ImmutableArray<RuleHit> Dropped(SyntaxNode node, RuleContext context)
    {
        if (node is not ExpressionStatementSyntax { Expression: InvocationExpressionSyntax or ConditionalAccessExpressionSyntax } statement || !IsInSynchronousCode(statement))
            return [];

        if (context.Model is not null && (!TaskTypes.IsWork(context.TypeOf(statement.Expression)) || IsMeant(statement.Expression, context)))
            return [];

        var shown = RuleGuards.Shown(statement.Expression);

        return [new("drops the task of " + shown, string.Create(CultureInfo.InvariantCulture, $"return or await it, or write _ = {shown} when nothing waits for it"))];
    }

    private static bool IsInSynchronousCode(ExpressionStatementSyntax statement) =>
        AsyncScope.FunctionOf(statement) is { } function and not GlobalStatementSyntax && !AsyncScope.IsAsync(function);

    private static bool IsMeant(ExpressionSyntax expression, RuleContext context) =>
        expression is InvocationExpressionSyntax call && (IsPassedThrough(call, context) || IsCheckedCall(call));

    private static bool IsCheckedCall(InvocationExpressionSyntax call) =>
        CallSyntax.ReceiverOf(call.Expression) is InvocationExpressionSyntax receiver
            && CallSyntax.NameOf(receiver.Expression) is "Received" or "ReceivedWithAnyArgs" or "DidNotReceive" or "DidNotReceiveWithAnyArgs";

    private static bool IsPassedThrough(InvocationExpressionSyntax call, RuleContext context) =>
        CallSyntax.NameOf(call.Expression) is "ContinueWith" || context.SymbolOf(call) is IMethodSymbol { OriginalDefinition.ReturnType: ITypeParameterSymbol };
}
