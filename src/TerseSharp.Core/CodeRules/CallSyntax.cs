using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class CallSyntax
{
    public static RuleHit Candidate { get; } = new("", "");

    public static string NameOf(ExpressionSyntax callee) => callee switch
    {
        MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
        MemberBindingExpressionSyntax binding => binding.Name.Identifier.ValueText,
        SimpleNameSyntax name => name.Identifier.ValueText,
        _ => "",
    };

    public static ExpressionSyntax? ReceiverOf(ExpressionSyntax callee) => callee switch
    {
        MemberAccessExpressionSyntax access => access.Expression,
        MemberBindingExpressionSyntax => callee.Ancestors()
            .OfType<ConditionalAccessExpressionSyntax>()
            .FirstOrDefault(access => access.WhenNotNull.Span.Contains(callee.Span))?.Expression,
        _ => null,
    };

    public static string TextOf(ExpressionSyntax expression)
    {
        var callee = expression is InvocationExpressionSyntax call ? call.Expression : expression;

        return callee is MemberBindingExpressionSyntax && ReceiverOf(callee) is { } receiver
            ? RuleGuards.Shown(receiver) + RuleGuards.Shown(expression)
            : RuleGuards.Shown(expression);
    }

    public static ExpressionSyntax Unwrapped(ExpressionSyntax awaited) =>
        awaited is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ConfigureAwait" or "WaitAsync" } access }
            ? Unwrapped(access.Expression)
            : awaited;
}
