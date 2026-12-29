using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core.CodeRules;

internal static class TypeContractsRule
{
    public const string Require = "require";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.TypeContracts, [SyntaxKind.ClassDeclaration, SyntaxKind.RecordDeclaration, SyntaxKind.StructDeclaration, SyntaxKind.RecordStructDeclaration, SyntaxKind.InterfaceDeclaration, SyntaxKind.EnumDeclaration, SyntaxKind.EnumMemberDeclaration], Judge),
    ];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        var declared = context.Settings(PolicyRule.TypeContracts, Require);

        if (declared.IsEmpty)
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return context.DeclaredBy(node) is { } symbol && !IsHidden(symbol) && IsFirstPart(symbol, node) && !NamedTypes.IsUnresolved(symbol)
            ? [.. declared.Select(TypeContractText.Parse).OfType<TypeContract>().Where(contract => contract.Covers(symbol, context.Path) && !contract.IsMetBy(symbol)).Select(contract => Hit(contract, symbol.Name))]
            : [];
    }

    private static bool IsHidden(ISymbol symbol) => symbol.DeclaredAccessibility is Accessibility.Private || (symbol.ContainingType is { } owner && IsHidden(owner));

    private static bool IsFirstPart(ISymbol symbol, SyntaxNode node) => symbol is not INamedTypeSymbol type || TypeFacts.IsFirstPart(type, node);

    private static RuleHit Hit(TypeContract contract, string name) => contract.DemandsAttribute
        ? new(name + " does not carry " + contract.Shown, "put " + contract.Shown + " on " + name) { Shape = contract.Shown }
        : new(name + " is no " + contract.Shown, "make " + name + " a " + contract.Shown + ", or give it a name the contract does not cover") { Shape = contract.Shown };
}
