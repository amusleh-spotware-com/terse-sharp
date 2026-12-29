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
        var shown = RuleGuards.Shown(expression);
        var leading = expression.DescendantNodesAndSelf().OfType<MemberBindingExpressionSyntax>().FirstOrDefault(binding => binding.SpanStart == expression.SpanStart);

        return leading is not null && ReceiverOf(leading) is { } receiver ? RuleGuards.Shown(receiver) + shown : shown;
    }

    public static ExpressionSyntax Unwrapped(ExpressionSyntax awaited) =>
        awaited is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ConfigureAwait" or "WaitAsync" } access }
            ? Unwrapped(access.Expression)
            : awaited;
}
