using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class KeptServices
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.KeptAlive, [SyntaxKind.InvocationExpression], Called)];

    private static ImmutableArray<RuleHit> Called(SyntaxNode node, RuleContext context) => node switch
    {
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Set" } access, ArgumentList.Arguments: { Count: 2 } entry } => Cached(access, entry.ToString(), context),
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name: GenericNameSyntax { Identifier.ValueText: "AddTransient", TypeArgumentList.Arguments: [.., var implementation] } } access } => Transient(access, implementation, context),
        _ => [],
    };

    private static ImmutableArray<RuleHit> Cached(MemberAccessExpressionSyntax access, string entry, RuleContext context) =>
        IsMethodOf(access, "Microsoft.Extensions.Caching.Memory.CacheExtensions", context)
            ? [new("caches an entry that never expires", RuleGuards.Shown(access) + "(" + entry + ", TimeSpan.FromMinutes(5))") { Advisory = true }]
            : [];

    private static ImmutableArray<RuleHit> Transient(MemberAccessExpressionSyntax access, TypeSyntax implementation, RuleContext context)
    {
        if (!IsMethodOf(access, "Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions", context))
            return [];

        if (context.Model is not null && !(context.TypeOf(implementation) is { TypeKind: TypeKind.Class } type && LifetimeOwners.IsDisposable(type)))
            return [];

        return [new("registers the disposable " + implementation + " as transient, so one resolved from the root provider lives until shutdown", "AddScoped" + ((GenericNameSyntax)access.Name).TypeArgumentList + "(), or create it where it is used and dispose it there") { Advisory = true }];
    }

    private static bool IsMethodOf(MemberAccessExpressionSyntax access, string type, RuleContext context) =>
        context.Model is null || RuleGuards.IsNamed(context.SymbolOf(access)?.ContainingType, type);
}
