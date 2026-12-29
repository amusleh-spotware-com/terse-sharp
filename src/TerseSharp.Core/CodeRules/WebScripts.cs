using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class WebScripts
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.WebSecurity, [SyntaxKind.InvocationExpression], Evaluated),
        new(PolicyRule.WebSecurity, [SyntaxKind.InvocationExpression], Stored),
    ];

    private static ImmutableArray<RuleHit> Evaluated(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || CodeOf(call, "eval") is not { } code)
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return AspNetTypes.IsDeclaredIn(context.SymbolOf(call), "Microsoft.JSInterop") && WebHtml.BuiltPart(code, context) is { } part
            ? [new("runs JavaScript built from " + RuleGuards.Shown(part) + " through eval", "write a JavaScript function and pass " + RuleGuards.Shown(part) + " to it as an argument")]
            : [];
    }

    private static ImmutableArray<RuleHit> Stored(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || KeyOf(call) is not { } key)
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return context.ConstantOf(key).Value is string name && IsToken(name) && IsStore(context.SymbolOf(call))
            ? [new("keeps " + name + " in localStorage, where every script on the page can read it", "keep it in a cookie with HttpOnly, Secure and SameSite that the server sets") { Advisory = true }]
            : [];
    }

    private static ExpressionSyntax? KeyOf(InvocationExpressionSyntax call) => CodeOf(call, "localStorage.setItem")
        ?? (CallSyntax.NameOf(call.Expression).StartsWith("SetItem", StringComparison.Ordinal) && call.ArgumentList.Arguments is [var key, _, ..] ? key.Expression : null);

    private static ExpressionSyntax? CodeOf(InvocationExpressionSyntax call, string function) =>
        call.ArgumentList.Arguments is [{ Expression: LiteralExpressionSyntax { Token.Value: string called } }, var given, ..] && called.Equals(function, StringComparison.Ordinal) ? given.Expression : null;

    private static bool IsToken(string name) =>
        name.EndsWith("token", StringComparison.OrdinalIgnoreCase) || name.Contains("jwt", StringComparison.OrdinalIgnoreCase);

    private static bool IsStore(ISymbol? target) =>
        AspNetTypes.IsDeclaredIn(target, "Microsoft.JSInterop") || AspNetTypes.IsDeclaredIn(target, "Blazored.LocalStorage");
}
