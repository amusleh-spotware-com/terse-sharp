using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal sealed record LifetimeLocal(VariableDeclaratorSyntax Declared, SyntaxNode Block)
{
    public string Name => Declared.Identifier.ValueText;

    public IEnumerable<IdentifierNameSyntax> References => LifetimeScope
        .Named([Block], Name)
        .Where(static reference => !LifetimeUses.IsMemberName(reference));

    public bool IsCaptured => References.Any(reference => LifetimeScope.Function(reference) != LifetimeScope.Function(Declared));

    public bool Stays => !IsCaptured && References.All(static reference => LifetimeUses.Classify(reference) is not LifetimeUse.Escape);

    public static LifetimeLocal? Holding(ExpressionSyntax created) =>
        LifetimeScope.Whole(created).Parent is EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax { Parent: LocalDeclarationStatementSyntax { Parent: { } block } } } declared }
            ? new(declared, block)
            : null;
}
