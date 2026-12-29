using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AspNetHubs
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.AspNetCore, [SyntaxKind.ClassDeclaration], Overloaded)];

    private static ImmutableArray<RuleHit> Overloaded(SyntaxNode node, RuleContext context)
    {
        if (node is not ClassDeclarationSyntax { BaseList.Types: [var first, ..] } hub || !LifetimeScope.TypeName(first.Type).Contains("Hub", StringComparison.Ordinal))
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        return RuleGuards.IsOrDerivesFrom(context.DeclaredBy(hub) as INamedTypeSymbol, "Microsoft.AspNetCore.SignalR.Hub")
            ? [.. Repeated(hub, context).Select(method => Hit(hub, method, context))]
            : [];
    }

    private static IEnumerable<MethodDeclarationSyntax> Repeated(ClassDeclarationSyntax hub, RuleContext context) => hub.Members
        .OfType<MethodDeclarationSyntax>()
        .Where(method => context.DeclaredBy(method) is IMethodSymbol { DeclaredAccessibility: Accessibility.Public, IsStatic: false, IsOverride: false })
        .GroupBy(method => NameOf(method, context), StringComparer.OrdinalIgnoreCase)
        .SelectMany(static group => group.Skip(1).Take(1));

    private static RuleHit Hit(ClassDeclarationSyntax hub, MethodDeclarationSyntax method, RuleContext context) =>
        new(hub.Identifier.ValueText + " has two hub methods named " + NameOf(method, context) + ", which SignalR refuses", "rename one of them, a hub method has no overloads") { At = method };

    private static string NameOf(MethodDeclarationSyntax method, RuleContext context) =>
        context.DeclaredBy(method)?.GetAttributes().FirstOrDefault(static attribute => RuleGuards.IsNamed(attribute.AttributeClass, "Microsoft.AspNetCore.SignalR.HubMethodNameAttribute")) is { ConstructorArguments: [{ Value: string name }] }
            ? name
            : method.Identifier.ValueText;
}
