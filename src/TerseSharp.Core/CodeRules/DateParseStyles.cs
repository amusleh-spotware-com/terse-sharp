using System.Collections.Frozen;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class DateParseStyles
{
    private static readonly FrozenSet<string> Conversions = FrozenSet.Create(StringComparer.Ordinal, nameof(DateTime.ToUniversalTime));

    public static RuleHit? Find(InvocationExpressionSyntax call, ArgumentSyntax? style, RuleContext context)
    {
        if (!DateReads.IsDateTime(context.SymbolOf(call)?.ContainingType) || DateScope.Mentions(call, Conversions))
            return null;

        return style is null ? Unstyled(call) : Assumed(style, context);
    }

    private static RuleHit? Unstyled(InvocationExpressionSyntax call) => StringCalls.NameOf(call) is nameof(DateTime.Parse)
        ? new("DateTime.Parse without DateTimeStyles turns a time in UTC into local time", StringCalls.With(call, "DateTimeStyles.RoundtripKind"))
        : null;

    private static RuleHit? Assumed(ArgumentSyntax style, RuleContext context) =>
        context.ConstantOf(style.Expression).Value is int flags && ((DateTimeStyles)flags & (DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal)) is DateTimeStyles.AssumeUniversal
            ? new("AssumeUniversal without AdjustToUniversal returns local time", RuleGuards.Shown(style) + " | DateTimeStyles.AdjustToUniversal")
            : null;
}
