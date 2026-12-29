using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class FormatTexts
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SuspiciousCode, [SyntaxKind.InvocationExpression], BrokenFormat),
    ];

    private static ImmutableArray<RuleHit> BrokenFormat(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || call.ArgumentList.Arguments.IndexOf(IsBraced) is not (>= 0 and var at))
            return [];

        if (context.Model is not null && !IsFormat(context.SymbolOf(call), at))
            return [];

        return Broken(call.ArgumentList.Arguments[at].Expression, context) is { } hit ? [hit] : [];
    }

    private static bool IsBraced(ArgumentSyntax argument) =>
        argument.Expression is InterpolatedStringExpressionSyntax
        || (argument.Expression is LiteralExpressionSyntax { Token.Value: string text } && text.AsSpan().ContainsAny('{', '}'));

    private static bool IsFormat(ISymbol? symbol, int at) =>
        symbol is IMethodSymbol method && ValueKinds.IsSystem(method) && TakesFormat(method.Parameters, at);

    private static bool TakesFormat(ImmutableArray<IParameterSymbol> parameters, int at) =>
        parameters.Length > at + 1 && parameters[at].Name is "format" && parameters[at + 1].Name.StartsWith("arg", StringComparison.Ordinal);

    private static RuleHit? Broken(ExpressionSyntax format, RuleContext context)
    {
        if (context.ConstantOf(format) is { HasValue: true, Value: string text })
            return IsBalanced(text) ? null : new(RuleGuards.Shown(format) + " is not a valid composite format", "close each hole as {0}, and write a plain brace as {{ or }}");

        return format is InterpolatedStringExpressionSyntax interpolated && WritesHoles(interpolated)
            ? null
            : new("an interpolated string is used as the format, so a brace in a value breaks it", "pass a constant format and the values as arguments, or use the interpolated string on its own");
    }

    private static bool WritesHoles(InterpolatedStringExpressionSyntax format) =>
        format.Contents.OfType<InterpolatedStringTextSyntax>().Any(static text => text.TextToken.Text.Contains('{', StringComparison.Ordinal));

    private static bool IsBalanced(ReadOnlySpan<char> format)
    {
        var rest = format;

        while (rest.IndexOfAny('{', '}') is >= 0 and var at)
        {
            var braces = rest[at..];
            var length = LengthOf(braces);

            if (length is 0)
                return false;

            rest = braces[length..];
        }

        return true;
    }

    private static int LengthOf(ReadOnlySpan<char> braces) => braces switch
    {
        ['{', '{', ..] or ['}', '}', ..] => 2,
        ['{', >= '0' and <= '9', ..] => braces.IndexOf('}') + 1,
        _ => 0,
    };
}
