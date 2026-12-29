using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ExposedCollections
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ImmutableData, [SyntaxKind.MethodDeclaration, SyntaxKind.PropertyDeclaration], HandedOut),
        new(PolicyRule.ImmutableData, [SyntaxKind.Parameter], Taken),
    ];

    private static ImmutableArray<RuleHit> HandedOut(SyntaxNode node, RuleContext context)
    {
        if (node is not MemberDeclarationSyntax member || !IsPublic(member) || ReadOnlyForm.Slot(TypeOf(member)) is not { } slot)
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        return context.DeclaredBy(member) is { } declared && IsOpen(declared, context) && ReadOnlyForm.ViewOf(slot, context) is { } view
            ? [new(declared.Name + " hands out a " + RuleGuards.Shown(slot) + " that callers can change", "declare it as " + view + ReadOnlyForm.Alternative(slot, context))]
            : [];
    }

    private static ImmutableArray<RuleHit> Taken(SyntaxNode node, RuleContext context)
    {
        if (node is not ParameterSyntax parameter || ReadOnlyForm.Slot(parameter.Type) is not { } slot || MethodOf(parameter) is not { } method)
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        return IsOpen(context.DeclaredBy(method), context) && ReadOnlyUses.Only(method, parameter, context) && ReadOnlyForm.ViewOf(slot, context) is { } view
            ? [new("parameter " + parameter.Identifier.ValueText + " is a " + RuleGuards.Shown(slot) + " that is only read", "take " + view)]
            : [];
    }

    private static BaseMethodDeclarationSyntax? MethodOf(ParameterSyntax parameter) =>
        ParameterScope.Body(parameter) is BaseMethodDeclarationSyntax method && IsPublic(method) && (method.Body ?? (SyntaxNode?)method.ExpressionBody) is not null ? method : null;

    private static bool IsPublic(MemberDeclarationSyntax member) =>
        member.Modifiers.Any(SyntaxKind.PublicKeyword) || member.Parent is InterfaceDeclarationSyntax;

    private static TypeSyntax? TypeOf(MemberDeclarationSyntax member) => member switch
    {
        MethodDeclarationSyntax method => method.ReturnType,
        PropertyDeclarationSyntax property => property.Type,
        _ => null,
    };

    private static bool IsOpen(ISymbol? declared, RuleContext context) =>
        declared is not null && IsVisible(declared) && !IsBound(declared, context);

    private static bool IsBound(ISymbol declared, RuleContext context) =>
        context.IsTest || MemberContracts.IsFixed(declared) || IsReadElsewhere(declared, context);

    private static bool IsReadElsewhere(ISymbol declared, RuleContext context) =>
        MutableByDesign.IsMarked(declared) || MutableByDesign.Covers(declared.ContainingType, context);

    private static bool IsVisible(ISymbol symbol) =>
        symbol.DeclaredAccessibility is Accessibility.Public && (symbol.ContainingType is null || IsVisible(symbol.ContainingType));
}
