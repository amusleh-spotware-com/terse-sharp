using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AspNetWorkers
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.AspNetCore, [SyntaxKind.MethodDeclaration], Hidden),
        new(PolicyRule.AspNetCore, [SyntaxKind.InvocationExpression], Doubled),
    ];

    private static ImmutableArray<RuleHit> Hidden(SyntaxNode node, RuleContext context)
    {
        if (node is not MethodDeclarationSyntax { Identifier.ValueText: "StartAsync", ParameterList.Parameters: [var token] } method || !Replaces(method))
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        return context.DeclaredBy(method)?.ContainingType is { } type && RuleGuards.IsOrDerivesFrom(type, "Microsoft.Extensions.Hosting.BackgroundService") && !IsIdle(type, context)
            ? [new("StartAsync does not call the base method, so ExecuteAsync never runs", (AsyncScope.IsAsync(method) ? "await" : "return") + " base.StartAsync(" + token.Identifier.ValueText + ") at the end")]
            : [];
    }

    private static bool Replaces(MethodDeclarationSyntax method) =>
        method.Modifiers.Any(SyntaxKind.OverrideKeyword) && !method.Modifiers.Any(SyntaxKind.AbstractKeyword) && !method.DescendantNodes().Any(StartsWork);

    private static bool StartsWork(SyntaxNode node) =>
        node is MemberAccessExpressionSyntax { Expression: BaseExpressionSyntax, Name.Identifier.ValueText: "StartAsync" } or IdentifierNameSyntax { Identifier.ValueText: "ExecuteAsync" };

    private static bool IsIdle(INamedTypeSymbol type, RuleContext context) =>
        type.GetMembers("ExecuteAsync") is [{ DeclaringSyntaxReferences: [var only] }]
        && !only.GetSyntax(context.Token).DescendantNodes().Any(static node => node is InvocationExpressionSyntax or AwaitExpressionSyntax);

    private static ImmutableArray<RuleHit> Doubled(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || CallSyntax.NameOf(call.Expression) is not "AddHostedService" || !AspNetChains.IsBare(call))
            return [];

        if (AspNetChains.TypesOf(call) is not [var worker] || Shared(call, worker) is not { } registered)
            return [];

        return context.Model is null || AspNetTypes.IsDeclaredIn(context.SymbolOf(call), AspNetTypes.Services)
            ? [new(worker + " is registered twice, so the hosted one and the injected one are two objects", "AddHostedService(provider => " + Resolved(registered, worker) + ")")]
            : [];
    }

    private static InvocationExpressionSyntax? Shared(InvocationExpressionSyntax call, TypeSyntax worker) => AspNetChains
        .Calls(AspNetChains.ScopeOf(call), "AddSingleton")
        .Where(AspNetChains.IsBare)
        .FirstOrDefault(other => AspNetChains.TypesOf(other) is [.., var made] && ValueShapes.Same(made, worker) && AspNetChains.SharesRoot(call, other));

    private static string Resolved(InvocationExpressionSyntax registered, TypeSyntax worker) => AspNetChains.TypesOf(registered) is [var service, _]
        ? "(" + worker + ")provider.GetRequiredService<" + service + ">()"
        : "provider.GetRequiredService<" + worker + ">()";
}
