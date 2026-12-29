using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AspNetNext
{
    public static bool IsNext(StatementSyntax statement, RuleContext context) => CallOf(statement) is { } call && Continues(call, context);

    public static bool SwapsBody(SyntaxNode node) => AspNetChains.ScopeOf(node)
        .DescendantNodes()
        .Any(static found => found is AssignmentExpressionSyntax { Left: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Body" } });

    private static InvocationExpressionSyntax? CallOf(StatementSyntax statement) =>
        WorkOf(statement) is { } work ? CallSyntax.Unwrapped(work) as InvocationExpressionSyntax : null;

    private static ExpressionSyntax? WorkOf(StatementSyntax statement) => statement switch
    {
        ExpressionStatementSyntax { Expression: AwaitExpressionSyntax awaited } => awaited.Expression,
        ReturnStatementSyntax { Expression: AwaitExpressionSyntax awaited } => awaited.Expression,
        ReturnStatementSyntax { Expression: { } returned } => returned,
        _ => null,
    };

    private static bool Continues(InvocationExpressionSyntax call, RuleContext context)
    {
        var callee = call.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Invoke" } access ? access.Expression : call.Expression;

        return context.Model is null
            ? CallSyntax.NameOf(callee).Contains("next", StringComparison.OrdinalIgnoreCase)
            : RuleGuards.IsNamed(context.TypeOf(callee), AspNetTypes.RequestDelegate) || IsStepOfUse(callee, context);
    }

    private static bool IsStepOfUse(ExpressionSyntax callee, RuleContext context) =>
        context.SymbolOf(callee) is IParameterSymbol { Type.TypeKind: TypeKind.Delegate, ContainingSymbol: IMethodSymbol { MethodKind: MethodKind.AnonymousFunction } }
        && callee.FirstAncestorOrSelf<AnonymousFunctionExpressionSyntax>() is { Parent: ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax used } }
        && IsUse(used, context);

    private static bool IsUse(InvocationExpressionSyntax used, RuleContext context) =>
        CallSyntax.NameOf(used.Expression) is "Use" && AspNetTypes.IsDeclaredIn(context.SymbolOf(used), AspNetTypes.Builders);
}
