using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class InheritanceRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.Inheritance, [SyntaxKind.ClassDeclaration, SyntaxKind.RecordDeclaration], Judge),
        .. OpenMembers.Rules,
    ];

    public static bool IsAllowed(INamedTypeSymbol type, RuleContext context) =>
        type.IsClosed || TypeFacts.IsListed(type, context.Settings(PolicyRule.Inheritance, "allowedBases"));

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not TypeDeclarationSyntax { BaseList.Types: [var listed, ..] } type)
            return [];

        if (context.Model is null)
            return TypeFacts.Candidate;

        if (context.TypeOf(listed.Type) is not INamedTypeSymbol { TypeKind: TypeKind.Class, OriginalDefinition: var parent } || !OwnBases.IsOwn(parent, context))
            return [];

        return IsAllowed(parent, context) || IsForced(type, parent, context) ? [] : OwnBases.Judged(type, parent, context);
    }

    private static bool IsForced(TypeDeclarationSyntax type, INamedTypeSymbol parent, RuleContext context) =>
        IsFoundByType(parent) || (context.DeclaredBy(type) is INamedTypeSymbol symbol && TypeFacts.IsMarkup(symbol));

    private static bool IsFoundByType(INamedTypeSymbol parent) =>
        RuleGuards.IsOrDerivesFrom(parent, "System.Exception") || RuleGuards.IsOrDerivesFrom(parent, "System.Attribute");
}
