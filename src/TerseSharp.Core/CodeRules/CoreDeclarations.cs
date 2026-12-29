using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class CoreDeclarations
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.FunctionalCore, [SyntaxKind.EventDeclaration], Event),
        new(PolicyRule.FunctionalCore, [SyntaxKind.EventFieldDeclaration], EventFields),
        new(PolicyRule.FunctionalCore, [SyntaxKind.ClassDeclaration], Base),
    ];

    private static ImmutableArray<RuleHit> Event(SyntaxNode node, RuleContext context) =>
        node is EventDeclarationSyntax declared && !IsRequired(declared, context) ? [Hit(declared.Identifier.ValueText)] : [];

    private static ImmutableArray<RuleHit> EventFields(SyntaxNode node, RuleContext context) => node is EventFieldDeclarationSyntax declared
        ? [.. declared.Declaration.Variables.Where(variable => !IsRequired(variable, context)).Select(static variable => Hit(variable.Identifier.ValueText) with { At = variable })]
        : [];

    private static bool IsRequired(SyntaxNode declared, RuleContext context) => context.DeclaredBy(declared) is { } symbol && MemberContracts.IsFixed(symbol);

    private static RuleHit Hit(string name) => new("declares the event " + name, "return the change as a value, or take a callback");

    private static ImmutableArray<RuleHit> Base(SyntaxNode node, RuleContext context)
    {
        if (node is not ClassDeclarationSyntax { BaseList: not null } declared)
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        return context.DeclaredBy(declared) is INamedTypeSymbol { BaseType: { DeclaringSyntaxReferences.IsEmpty: false } parent } && HasBehaviour(parent)
            ? [new("class " + declared.Identifier.ValueText + " inherits behaviour from " + parent.Name, "call the shared logic as a function, or take a " + parent.Name + " as a parameter")]
            : [];
    }

    private static bool HasBehaviour(INamedTypeSymbol parent) =>
        parent.GetMembers().Any(static member => member is IMethodSymbol { MethodKind: MethodKind.Ordinary, IsAbstract: false, IsStatic: false, IsImplicitlyDeclared: false });
}
