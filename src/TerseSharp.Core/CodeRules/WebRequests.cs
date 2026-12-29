using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class WebRequests
{
    private static readonly FrozenSet<string> Names = FrozenSet.Create(
        StringComparer.Ordinal,
        "GetAsync", "GetStringAsync", "GetStreamAsync", "GetByteArrayAsync", "GetFromJsonAsync", "PostAsync", "PostAsJsonAsync", "PutAsync", "PutAsJsonAsync", "PatchAsync", "DeleteAsync");

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.WebSecurity, [SyntaxKind.InvocationExpression, SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression], Judge),
    ];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (AddressOf(node) is not { } address)
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return IsSender(context.SymbolOf(node)?.ContainingType) && WebTexts.UncheckedLead(address, context) is { } input
            ? [new("requests the address in " + RuleGuards.Shown(input) + ", which the caller chose, so it can reach internal services", "compare " + HostOf(input, context) + " with a list of known hosts before the call") { Advisory = true }]
            : [];
    }

    private static ExpressionSyntax? AddressOf(SyntaxNode node) => node switch
    {
        InvocationExpressionSyntax { ArgumentList.Arguments: [var address, ..] } call when Names.Contains(CallSyntax.NameOf(call.Expression)) => address.Expression,
        BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: [_, var address] } when CreatedTypes.NameOf(node) is "HttpRequestMessage" => address.Expression,
        _ => null,
    };

    private static bool IsSender(ITypeSymbol? owner) =>
        AspNetTypes.IsAny(owner, "System.Net.Http.HttpClient", "System.Net.Http.HttpRequestMessage", "System.Net.Http.Json.HttpClientJsonExtensions");

    private static string HostOf(ExpressionSyntax input, RuleContext context) =>
        RuleGuards.IsNamed(context.TypeOf(input), "System.Uri") ? RuleGuards.Shown(input) + ".Host" : "new Uri(" + RuleGuards.Shown(input) + ").Host";
}
