using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ComponentContracts
{
    public static ImmutableArray<RuleHit> Disposal(SyntaxNode node, RuleContext context)
    {
        if (node is not MethodDeclarationSyntax { Identifier.ValueText: "Dispose" or "DisposeAsync", ParameterList.Parameters.Count: 0 } method)
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return BlazorTypes.ComponentOf(method, context) is { IsAbstract: false } component && IsOrphan(context.DeclaredBy(method), component)
            ? [Undisposed(component.Name, method.Identifier.ValueText)]
            : [];
    }

    public static ImmutableArray<RuleHit> Authorization(SyntaxNode node, RuleContext context)
    {
        if (node is not AttributeSyntax { Parent.Parent: ClassDeclarationSyntax } attribute || !ComponentProperties.MarkerOf(attribute).Contains("Authorize", StringComparison.Ordinal))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return IsAuthorize(context.SymbolOf(attribute)) && BlazorTypes.ComponentOf(node, context) is { } component && IsOnlyShown(component)
            ? [new("[" + ComponentProperties.MarkerOf(attribute) + "] on " + component.Name + " has no effect, the router checks it only on a component with a route", "wrap the content in <AuthorizeView>, or put the attribute on the page that shows " + component.Name)]
            : [];
    }

    private static RuleHit Undisposed(string component, string method)
    {
        var contract = method is "Dispose" ? "IDisposable" : "IAsyncDisposable";

        return new(component + "." + method + " is never called, " + component + " does not implement " + contract, "add " + contract + " to " + component + ", in a .razor file with @implements " + contract);
    }

    private static bool IsOrphan(ISymbol? method, INamedTypeSymbol component) =>
        method is IMethodSymbol { DeclaredAccessibility: Accessibility.Public, IsStatic: false, IsOverride: false } && !IsDisposable(component);

    private static bool IsDisposable(INamedTypeSymbol component) =>
        RuleGuards.IsOrDerivesFrom(component, "System.IDisposable") || RuleGuards.IsOrDerivesFrom(component, "System.IAsyncDisposable");

    private static bool IsAuthorize(ISymbol? constructor) =>
        RuleGuards.IsOrDerivesFrom(constructor?.ContainingType, "Microsoft.AspNetCore.Authorization.AuthorizeAttribute");

    private static bool IsOnlyShown(INamedTypeSymbol component) =>
        (component.IsSealed || HasMarkup(component)) && !BlazorTypes.Has(component, "Microsoft.AspNetCore.Components.RouteAttribute");

    private static bool HasMarkup(INamedTypeSymbol component) => component.DeclaringSyntaxReferences.Any(static declared =>
        declared.SyntaxTree.FilePath.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase) && declared.SyntaxTree.FilePath.Contains("_razor.", StringComparison.OrdinalIgnoreCase));
}
