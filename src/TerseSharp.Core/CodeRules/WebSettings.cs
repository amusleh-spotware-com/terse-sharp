using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal sealed record WebSetting(string Name, string Space, bool Unsafe, RuleHit Hit)
{
    public bool Owns(ISymbol? symbol) => symbol?.ContainingNamespace?.ToDisplayString().StartsWith(Space, StringComparison.Ordinal) is true;
}

internal static class WebSettings
{
    private static readonly FrozenDictionary<string, WebSetting> Properties = ByName(
    [
        new("RequireSignedTokens", "Microsoft.IdentityModel.Tokens", false, new("accepts a token that nobody signed", "leave RequireSignedTokens at true and set Authority or IssuerSigningKey")),
        new("RequireHttpsMetadata", "Microsoft.AspNetCore.Authentication", false, new("lets the signing keys come over plain HTTP, where they can be replaced on the way", "RequireHttpsMetadata = !environment.IsDevelopment(), which refuses an Authority without https in production") { Advisory = true }),
        new("DetailedErrors", "Microsoft.AspNetCore.Components", true, new("sends the details of every exception to the browser", "DetailedErrors = environment.IsDevelopment(), with the IHostEnvironment of the application") { Advisory = true }),
    ]);

    private static readonly FrozenDictionary<string, WebSetting> Calls = ByName(
    [
        new("UseDeveloperExceptionPage", "Microsoft.AspNetCore.Builder", true, new("shows source code and headers to everyone who causes an error", "call it inside if (environment.IsDevelopment()), and UseExceptionHandler(\"/error\") otherwise") { Advisory = true }),
        new("EnableSensitiveDataLogging", "Microsoft.EntityFrameworkCore", true, new("writes parameter values and keys to the log", "EnableSensitiveDataLogging(environment.IsDevelopment())") { Advisory = true }),
    ]);

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.WebSecurity, [SyntaxKind.SimpleAssignmentExpression], Assigned),
        new(PolicyRule.WebSecurity, [SyntaxKind.InvocationExpression], Called),
    ];

    private static FrozenDictionary<string, WebSetting> ByName(ImmutableArray<WebSetting> settings) =>
        settings.ToFrozenDictionary(static setting => setting.Name, StringComparer.Ordinal);

    private static ImmutableArray<RuleHit> Assigned(SyntaxNode node, RuleContext context)
    {
        if (node is not AssignmentExpressionSyntax assigned || !Properties.TryGetValue(CallSyntax.NameOf(assigned.Left), out var setting))
            return [];

        return context.Model is null || (IsGiven(assigned.Right, setting, context) && setting.Owns(context.SymbolOf(assigned.Left)))
            ? [setting.Hit]
            : [];
    }

    private static ImmutableArray<RuleHit> Called(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || !Calls.TryGetValue(CallSyntax.NameOf(call.Expression), out var setting))
            return [];

        return context.Model is null || (call.ArgumentList.Arguments.All(argument => IsGiven(argument.Expression, setting, context)) && setting.Owns(context.SymbolOf(call)))
            ? [setting.Hit]
            : [];
    }

    private static bool IsGiven(ExpressionSyntax value, WebSetting setting, RuleContext context) =>
        context.ConstantOf(value) is { HasValue: true, Value: bool given } && given == setting.Unsafe;
}
