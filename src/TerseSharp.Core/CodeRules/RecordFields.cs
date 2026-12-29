using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class RecordFields
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ImmutableData, [SyntaxKind.FieldDeclaration], Judge),
    ];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not FieldDeclarationSyntax { Parent: RecordDeclarationSyntax owner } field || !owner.IsKind(SyntaxKind.RecordDeclaration) || IsSettled(field))
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        if (context.DeclaredBy(owner) is not INamedTypeSymbol type || MutableByDesign.Covers(type, context))
            return [];

        var parts = LifetimeScope.Parts(owner, context);

        return [.. field.Declaration.Variables.Where(variable => !IsOwnState(field, variable, parts)).Select(variable => Hit(field, variable, owner))];
    }

    private static bool IsSettled(FieldDeclarationSyntax field) =>
        field.Modifiers.Any(static modifier => modifier.Kind() is SyntaxKind.ReadOnlyKeyword or SyntaxKind.ConstKeyword or SyntaxKind.StaticKeyword or SyntaxKind.VolatileKeyword);

    private static bool IsOwnState(FieldDeclarationSyntax field, VariableDeclaratorSyntax variable, ImmutableArray<SyntaxNode> parts) =>
        LifetimeScope.IsPrivate(field) && parts.Any(part => NameWrites.ChangesMember(part, variable.Identifier.ValueText));

    private static RuleHit Hit(FieldDeclarationSyntax field, VariableDeclaratorSyntax variable, RecordDeclarationSyntax owner)
    {
        var modifiers = field.Modifiers.Count > 0 ? field.Modifiers + " " : "";
        var name = variable.Identifier.ValueText;

        return new(
            "field " + name + " of record " + owner.Identifier.ValueText + " is not readonly",
            modifiers + "readonly " + RuleGuards.Shown(field.Declaration.Type) + " " + name)
        {
            At = variable,
        };
    }
}
