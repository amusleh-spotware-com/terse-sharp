using System.Collections.Immutable;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal sealed record LifetimeField(VariableDeclaratorSyntax Declared, ImmutableArray<IdentifierNameSyntax> Uses)
{
    public string Name => Declared.Identifier.ValueText;

    public IEnumerable<ExpressionSyntax> Values => Uses
        .Select(Assigned)
        .Prepend(Declared.Initializer?.Value)
        .OfType<ExpressionSyntax>()
        .Where(static value => value.ToString() is not ("null" or "null!" or "default" or "default!"));

    public bool IsLeftOpen => Uses.All(static use => Assigned(use) is not null || LifetimeUses.Classify(use) is LifetimeUse.Look);

    public static LifetimeField Reading(VariableDeclaratorSyntax declared, TypeDeclarationSyntax owner, RuleContext context) => new(
        declared,
        [.. LifetimeScope.Named(LifetimeScope.Parts(owner, context), declared.Identifier.ValueText).Where(static use => !LifetimeUses.IsMemberName(use))]);

    public static ExpressionSyntax? Assigned(IdentifierNameSyntax use)
    {
        var whole = LifetimeScope.Whole(use);

        return whole.Parent is AssignmentExpressionSyntax assigned && assigned.Left == whole ? assigned.Right : null;
    }
}
