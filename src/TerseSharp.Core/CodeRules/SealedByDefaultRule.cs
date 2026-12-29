using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SealedByDefaultRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SealedByDefault, [SyntaxKind.ClassDeclaration, SyntaxKind.RecordDeclaration], Judge),
    ];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not TypeDeclarationSyntax type || type.Modifiers.Any(IsDecision))
            return [];

        return context.Model is null || IsOpenByAccident(type, context) ? [Hit(type)] : [];
    }

    private static bool IsDecision(SyntaxToken modifier) =>
        modifier.Kind() is SyntaxKind.SealedKeyword or SyntaxKind.StaticKeyword or SyntaxKind.AbstractKeyword or SyntaxKind.ClosedKeyword;

    private static bool IsOpenByAccident(TypeDeclarationSyntax type, RuleContext context) =>
        context.DeclaredBy(type) is INamedTypeSymbol symbol && IsUndecided(symbol, type) && !IsMeantOpen(symbol, context);

    private static bool IsUndecided(INamedTypeSymbol symbol, TypeDeclarationSyntax type) =>
        symbol is { IsSealed: false, IsStatic: false, IsAbstract: false, IsClosed: false } && TypeFacts.IsFirstPart(symbol, type);

    private static bool IsMeantOpen(INamedTypeSymbol symbol, RuleContext context) =>
        IsExempt(symbol, context) || symbol.GetMembers().Any(IsOpenMember) || RuntimeDerivations.IsDerived(symbol, context);

    private static bool IsExempt(INamedTypeSymbol symbol, RuleContext context) =>
        TypeFacts.IsMarkup(symbol)
        || IsPublicLeftOut(symbol, context)
        || TypeFacts.IsListed(symbol, context.Settings(PolicyRule.SealedByDefault, "openTypes"));

    private static bool IsPublicLeftOut(INamedTypeSymbol symbol, RuleContext context) =>
        context.Setting(PolicyRule.SealedByDefault, "public") == bool.FalseString && TypeFacts.IsVisibleOutside(symbol);

    private static bool IsOpenMember(ISymbol member) => member switch
    {
        { IsImplicitlyDeclared: true } or IMethodSymbol { AssociatedSymbol: not null } => false,
        IPropertySymbol property => IsOpen(property) || IsOpen(property.GetMethod) || IsOpen(property.SetMethod),
        _ => IsOpen(member),
    };

    private static bool IsOpen(ISymbol? member) =>
        member is { IsOverride: false }
        && (member.IsVirtual || member.DeclaredAccessibility is Accessibility.Protected or Accessibility.ProtectedOrInternal or Accessibility.ProtectedAndInternal);

    private static RuleHit Hit(TypeDeclarationSyntax type) => new(
        TypeFacts.Word(type) + " " + type.Identifier.ValueText + " is not sealed, static, abstract or closed, and nothing derives from it",
        "write " + TypeFacts.Header(type, "sealed") + ", or name it in openTypes when a proxy, a mock or a caller derives from it");
}
