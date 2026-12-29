using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SettableProperties
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ImmutableData, [SyntaxKind.PropertyDeclaration], Judge),
    ];

    public static bool HasSetter(PropertyDeclarationSyntax property) =>
        property.AccessorList is { Accessors: { Count: 2 } accessors }
        && accessors.All(static accessor => accessor is { Body: null, ExpressionBody: null })
        && accessors.Any(SyntaxKind.SetAccessorDeclaration);

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not PropertyDeclarationSyntax property || !IsOpen(property))
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        return property.Parent switch
        {
            ClassDeclarationSyntax owner when !DataClasses.IsReported(owner, context) && !IsChanged(property, owner, context) && MayBeInit(property, context) =>
                [Hit(property, ", or a method that returns a changed copy") with { Advisory = true }],
            RecordDeclarationSyntax owner when owner.IsKind(SyntaxKind.RecordDeclaration) && MayBeInit(property, context) =>
                [Hit(property, ", and a copy made using with where it changes")],
            _ => [],
        };
    }

    private static bool IsOpen(PropertyDeclarationSyntax property) =>
        HasSetter(property)
        && property.AccessorList?.Accessors.All(static accessor => accessor.Modifiers.Count is 0) is true
        && !property.Modifiers.Any(static modifier => modifier.Kind() is SyntaxKind.StaticKeyword or SyntaxKind.AbstractKeyword or SyntaxKind.VirtualKeyword or SyntaxKind.OverrideKeyword or SyntaxKind.PartialKeyword);

    private static bool IsChanged(PropertyDeclarationSyntax property, ClassDeclarationSyntax owner, RuleContext context) =>
        LifetimeScope.Parts(owner, context)
            .Append(property.Ancestors().Last())
            .Any(scope => NameWrites.ChangesMember(scope, property.Identifier.ValueText));

    private static bool MayBeInit(PropertyDeclarationSyntax property, RuleContext context) =>
        context.DeclaredBy(property) is { } declared
        && !IsNeeded(declared, context)
        && context.CompilesOrSkips(PolicyRule.ImmutableData, LanguageFeature.InitAccessor);

    private static bool IsNeeded(ISymbol declared, RuleContext context) =>
        MutableByDesign.Covers(declared.ContainingType, context) || MemberContracts.NeedsSetter(declared);

    private static RuleHit Hit(PropertyDeclarationSyntax property, string change)
    {
        var modifiers = property.Modifiers.Count > 0 ? property.Modifiers + " " : "";

        return new(
            "property " + property.Identifier.ValueText + " can be set after construction",
            modifiers + RuleGuards.Shown(property.Type) + " " + property.Identifier.ValueText + " { get; init; }" + change);
    }
}
