using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LocalUses
{
    public static ImmutableArray<IdentifierNameSyntax> UsesOf(VariableDeclaratorSyntax variable, RuleContext context) =>
        context.DeclaredBy(variable) is ILocalSymbol local && variable.FirstAncestorOrSelf<MemberDeclarationSyntax>() is { } member
            ? [.. member.DescendantNodes().OfType<IdentifierNameSyntax>().Where(use => SymbolEqualityComparer.Default.Equals(context.SymbolOf(use), local))]
            : [];

    public static VariableDeclaratorSyntax? VariableOf(ExpressionSyntax value) =>
        value.Parent is EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent.Parent: LocalDeclarationStatementSyntax } variable } ? variable : null;
}
