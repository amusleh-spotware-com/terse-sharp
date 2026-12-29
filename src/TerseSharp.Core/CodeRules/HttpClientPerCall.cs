using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class HttpClientPerCall
{
    public static ImmutableArray<CodeRule> Rules { get; } =
        [new(PolicyRule.LifetimeAndLocks, [SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression], Created)];

    private static ImmutableArray<RuleHit> Created(SyntaxNode node, RuleContext context)
    {
        if (node is not BaseObjectCreationExpressionSyntax created || context.IsTest || !IsPerCall(created))
            return [];

        if (context.Model is not null && !IsOwnClient(created, context))
            return [];

        return [new("creates an HttpClient on every call", Fix(created, context))];
    }

    private static bool IsPerCall(BaseObjectCreationExpressionSyntax created) =>
        LifetimeScope.MayCreate(created, "HttpClient")
        && IsRepeated(created)
        && IsShortLived(created);

    private static bool IsRepeated(SyntaxNode node) =>
        LifetimeScope.Function(node) is not null
        && LifetimeScope.Owner(node) is not null
        && !node.Ancestors().OfType<MethodDeclarationSyntax>().Any(static method => method.Identifier.ValueText is "Main");

    private static bool IsShortLived(BaseObjectCreationExpressionSyntax created) => LifetimeFates.FateOf(created) switch
    {
        CreatedFate.Using or CreatedFate.Step => true,
        CreatedFate.Local => LifetimeLocal.Holding(created) is { Stays: true },
        _ => false,
    };

    private static bool IsOwnClient(BaseObjectCreationExpressionSyntax created, RuleContext context) =>
        RuleGuards.IsNamed(context.TypeOf(created), "System.Net.Http.HttpClient") && !IsLent(created, context);

    private static bool IsLent(BaseObjectCreationExpressionSyntax created, RuleContext context) => created.ArgumentList?.Arguments switch
    {
        [_, { Expression: var disposes }] when !disposes.IsKind(SyntaxKind.TrueLiteralExpression) => true,
        [var handler, ..] => context.SymbolOf(handler.Expression) is IFieldSymbol or IPropertySymbol or IParameterSymbol,
        _ => false,
    };

    private static string Fix(BaseObjectCreationExpressionSyntax created, RuleContext context) => context switch
    {
        _ when created.ArgumentList is { Arguments: [var handler, ..] } => "share one client over one handler in static readonly fields, and keep the settings of " + RuleGuards.Shown(handler),
        _ when context.References("System.Net.Http.IHttpClientFactory") => "take IHttpClientFactory and call CreateClient(), which reuses the connections",
        _ when context.Resolves("System.Net.Http.SocketsHttpHandler", "PooledConnectionLifetime") => "share one, set up like this one: static readonly HttpClient Client = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) })",
        _ => "share one client in a static readonly field",
    };
}
