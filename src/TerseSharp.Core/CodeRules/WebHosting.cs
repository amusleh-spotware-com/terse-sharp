using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class WebProxies
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.WebSecurity, [SyntaxKind.InvocationExpression], Judge)];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || ClearedList(call) is not { Name.Identifier.ValueText: "KnownProxies", Expression: var options } || !TrustsAll(WebGuards.ScopeOf(call), options))
            return [];

        return context.Model is null || RuleGuards.IsNamed(context.TypeOf(options), "Microsoft.AspNetCore.Builder.ForwardedHeadersOptions")
            ? [new("believes the X-Forwarded headers of every caller, so a client can choose its own address", "add your proxy after the clear: " + RuleGuards.Shown(options) + ".KnownProxies.Add(IPAddress.Parse(\"10.0.0.1\"))") { Advisory = true }]
            : [];
    }

    private static MemberAccessExpressionSyntax? ClearedList(InvocationExpressionSyntax call) =>
        CallSyntax.NameOf(call.Expression) is "Clear" ? CallSyntax.ReceiverOf(call.Expression) as MemberAccessExpressionSyntax : null;

    private static bool TrustsAll(SyntaxNode scope, ExpressionSyntax options) =>
        scope.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(static call => ClearedList(call)?.Name.Identifier.ValueText is "KnownNetworks" or "KnownIPNetworks")
        && !scope.DescendantNodes().Any(node => Names(node, options));

    private static bool Names(SyntaxNode node, ExpressionSyntax options) => node switch
    {
        InvocationExpressionSyntax call when CallSyntax.NameOf(call.Expression) is "Add" => CallSyntax.ReceiverOf(call.Expression) is { } list && CallSyntax.NameOf(list).StartsWith("Known", StringComparison.Ordinal),
        InvocationExpressionSyntax call when CallSyntax.NameOf(call.Expression) is not "UseForwardedHeaders" => call.ArgumentList.Arguments.Any(argument => OperandSyntax.AreSame(argument.Expression, options)),
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: "None" } none => CallSyntax.NameOf(none.Expression) is "ForwardedHeaders",
        _ => false,
    };
}

internal static class WebKeyStores
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.WebSecurity, [SyntaxKind.InvocationExpression], Judge)];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || !CallSyntax.NameOf(call.Expression).StartsWith("PersistKeysTo", StringComparison.Ordinal))
            return [];

        if (Outermost(call).Parent is not ExpressionStatementSyntax || IsProtected(WebGuards.ScopeOf(call)))
            return [];

        return context.Model is null || AspNetTypes.IsDeclaredIn(context.SymbolOf(call), "Microsoft.AspNetCore.DataProtection")
            ? [new("stores the data protection keys as plain text, and they sign every login cookie", "add .ProtectKeysWithCertificate(certificate) to the chain") { Advisory = true }]
            : [];
    }

    private static ExpressionSyntax Outermost(ExpressionSyntax call) =>
        call.Parent is MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax next } ? Outermost(next) : call;

    private static bool IsProtected(SyntaxNode scope) => ExceptionSyntax.Mentions(scope, "XmlEncryptor")
        || scope.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(static call => CallSyntax.NameOf(call.Expression).StartsWith("ProtectKeysWith", StringComparison.Ordinal));
}
