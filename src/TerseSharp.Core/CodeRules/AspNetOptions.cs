using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AspNetOptions
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.AspNetCore, [SyntaxKind.InvocationExpression], Unchecked),
        new(PolicyRule.AspNetCore, [SyntaxKind.InvocationExpression], Misplaced),
    ];

    private static ImmutableArray<RuleHit> Unchecked(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || CallSyntax.NameOf(call.Expression) is not "ValidateDataAnnotations" || !EndsUnstarted(call))
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        return context.SymbolOf(call) is IMethodSymbol { TypeArguments: [var options] } method && AspNetTypes.IsDeclaredIn(method, AspNetTypes.Services) && context.Resolves("Microsoft.Extensions.DependencyInjection.OptionsBuilderExtensions", "ValidateOnStart")
            ? [new(options.Name + " is checked when it is first read, not when the application starts", "end the chain with .ValidateOnStart()") { Advisory = true }]
            : [];
    }

    private static bool EndsUnstarted(InvocationExpressionSyntax call)
    {
        var outer = call;

        while (outer.Parent is MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax next })
            outer = next;

        var names = AspNetChains.Links(outer).Select(static link => CallSyntax.NameOf(link.Expression)).ToArray();

        return outer.Parent is ExpressionStatementSyntax && names.Contains("AddOptions") && !names.Contains("ValidateOnStart");
    }

    private static ImmutableArray<RuleHit> Misplaced(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Configure" } access } call)
            return [];

        if (AspNetChains.TypesOf(call) is not [var options] || LifetimeScope.TypeName(options) is not "JsonOptions" || !IsMinimal(call.SyntaxTree.GetRoot()))
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        return RuleGuards.IsNamed(context.TypeOf(options), "Microsoft.AspNetCore.Mvc.JsonOptions") && context.Resolves("Microsoft.Extensions.DependencyInjection.HttpJsonServiceExtensions")
            ? [new("configures the JsonOptions of controllers, which minimal API endpoints never read", "call " + RuleGuards.Shown(access.Expression) + ".ConfigureHttpJsonOptions(...) instead") { Advisory = true }]
            : [];
    }

    private static bool IsMinimal(SyntaxNode root)
    {
        var names = root.DescendantNodes().OfType<InvocationExpressionSyntax>().Select(static call => CallSyntax.NameOf(call.Expression)).ToArray();

        return names.Any(static name => name is "MapGet" or "MapPost" or "MapPut" or "MapPatch" or "MapDelete") && !names.Any(UsesControllers);
    }

    private static bool UsesControllers(string name) =>
        name.StartsWith("AddControllers", StringComparison.Ordinal) || name.StartsWith("AddMvc", StringComparison.Ordinal) || name is "MapControllers" or "AddRazorPages";
}
