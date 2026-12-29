using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class KeptRegistrations
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.KeptAlive, [SyntaxKind.InvocationExpression], Dropped),
        new(PolicyRule.KeptAlive, [SyntaxKind.InvocationExpression], Watched),
    ];

    private static ImmutableArray<RuleHit> Dropped(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } call || LifetimeFates.FateOf(call) is not CreatedFate.Dropped || Kept(access) is not { } fix)
            return [];

        if (context.Model is not null && !(IsRegistration(access, context) && IsShortLived(call, context)))
            return [];

        return [new("drops what " + RuleGuards.Shown(access) + " returns, so nothing can end it", fix + RuleGuards.Shown(access) + "(...)") { Advisory = true }];
    }

    private static string? Kept(MemberAccessExpressionSyntax access) => access.Name.Identifier.ValueText switch
    {
        "Register" or "UnsafeRegister" when AwaitsAfter(access) => "keep it and dispose it: using var registration = ",
        "Register" or "UnsafeRegister" or "Subscribe" or "OnChange" => "keep it in a field and dispose it in Dispose: _registration = ",
        _ => null,
    };

    private static bool AwaitsAfter(SyntaxNode node) => LifetimeScope.Function(node) is { } function && function
        .DescendantNodes()
        .OfType<AwaitExpressionSyntax>()
        .Any(awaited => awaited.SpanStart > node.Span.End && LifetimeScope.Function(awaited) == function);

    private static bool IsRegistration(MemberAccessExpressionSyntax access, RuleContext context) => context.SymbolOf(access) switch
    {
        IMethodSymbol { Name: "Subscribe" } method => RuleGuards.IsNamed(method.ReturnType, "System.IDisposable") && LifetimeSources.IsReceived(access.Expression, context),
        IMethodSymbol { Name: "OnChange", ContainingType: var type } => RuleGuards.FullName(type) is "Microsoft.Extensions.Primitives.ChangeToken" or "Microsoft.Extensions.Options.IOptionsMonitor`1" or "Microsoft.Extensions.Options.OptionsMonitorExtensions",
        IMethodSymbol method => RuleGuards.IsNamed(method.ContainingType, "System.Threading.CancellationToken") && context.SymbolOf(access.Expression) is IParameterSymbol { ContainingSymbol: IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.Ordinary } } or IFieldSymbol,
        _ => false,
    };

    private static bool IsShortLived(SyntaxNode node, RuleContext context) =>
        LifetimeScope.Owner(node) is { } owner && !LifetimeOwners.IsApplicationLifetime(owner, context);

    private static ImmutableArray<RuleHit> Watched(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "AddValueChanged" } access } call || LifetimeScope.Owner(call) is not { } owner)
            return [];

        if (context.Model is not null && !IsLeftWatching(access, owner, context))
            return [];

        return [new("adds a value-changed handler that nothing removes", "in Dispose: " + RuleGuards.Shown(access.Expression) + ".RemoveValueChanged" + call.ArgumentList)];
    }

    private static bool IsLeftWatching(MemberAccessExpressionSyntax access, TypeDeclarationSyntax owner, RuleContext context) =>
        RuleGuards.IsOrDerivesFrom(context.SymbolOf(access)?.ContainingType, "System.ComponentModel.PropertyDescriptor")
        && !LifetimeScope.Named(LifetimeScope.Parts(owner, context), "RemoveValueChanged").Any()
        && !LifetimeOwners.IsApplicationLifetime(owner, context);
}
