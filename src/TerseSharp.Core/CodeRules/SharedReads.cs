using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SharedReads
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.FunctionalCore, [SyntaxKind.IdentifierName], Judge),
    ];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not IdentifierNameSyntax { Parent: not (InvocationExpressionSyntax or TypeSyntax) } reference || ImpureCalls.IsNameOnly(reference))
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        if (context.SymbolOf(reference) is not { IsStatic: true, DeclaringSyntaxReferences.IsEmpty: false } used || !CanChange(used) || !IsFirst(reference))
            return [];

        return [new("uses " + used.ContainingType.Name + "." + used.Name + ", static state that can change", "take " + used.Name + " as a parameter, and return the new value where this changes it")];
    }

    private static bool CanChange(ISymbol used) => used
        is IFieldSymbol { IsReadOnly: false, IsConst: false }
        or IPropertySymbol { SetMethod.IsInitOnly: false };

    private static bool IsFirst(IdentifierNameSyntax reference) =>
        reference.FirstAncestorOrSelf<MemberDeclarationSyntax>() is not { } member
        || LifetimeScope.Named([member], reference.Identifier.ValueText).First() == reference;
}
