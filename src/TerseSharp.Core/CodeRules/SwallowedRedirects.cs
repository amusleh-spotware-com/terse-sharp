using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SwallowedRedirects
{
    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || CallSyntax.NameOf(call.Expression) is not "NavigateTo" || !IsSwallowed(call))
            return [];

        if (context.Model is not null && !(IsNavigation(context.SymbolOf(call)) && MayRenderStatically(call, context)))
            return [];

        return [new("the catch around NavigateTo swallows the NavigationException that carries the redirect in static rendering", "call NavigateTo after the try, or put catch (NavigationException) { throw; } first") { Advisory = true }];
    }

    private static bool IsSwallowed(InvocationExpressionSyntax call) =>
        call.Ancestors()
            .TakeWhile(static ancestor => ancestor is not (MemberDeclarationSyntax or AnonymousFunctionExpressionSyntax))
            .OfType<TryStatementSyntax>()
            .FirstOrDefault(tried => tried.Block.Span.Contains(call.Span))
            ?.Catches.FirstOrDefault(TakesNavigation) is { Filter: null } taken
        && Swallows(taken);

    private static bool TakesNavigation(CatchClauseSyntax clause) =>
        clause.Declaration is null || NameOf(clause) is "Exception" or "NavigationException";

    private static bool Swallows(CatchClauseSyntax clause) =>
        NameOf(clause) is not "NavigationException" && !clause.Block.DescendantNodes().OfType<ThrowStatementSyntax>().Any();

    private static string? NameOf(CatchClauseSyntax clause) => clause.Declaration?.Type switch
    {
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        _ => null,
    };

    private static bool IsNavigation(ISymbol? called) =>
        RuleGuards.IsOrDerivesFrom(called?.ContainingType, "Microsoft.AspNetCore.Components.NavigationManager");

    private static bool MayRenderStatically(InvocationExpressionSyntax call, RuleContext context) =>
        BlazorTypes.ComponentOf(call, context) is { } component && !BlazorTypes.RunsInBrowser(context) && IsInRequest(call, component);

    private static bool IsInRequest(InvocationExpressionSyntax call, INamedTypeSymbol component) =>
        EarlyScriptCalls.IsFirstRender(StraightPath.FunctionOf(call)) || BlazorTypes.IsRequestBound(component);
}
