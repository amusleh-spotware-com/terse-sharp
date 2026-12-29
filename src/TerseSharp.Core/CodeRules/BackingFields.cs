using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class BackingFields
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ModernApi, [SyntaxKind.PropertyDeclaration], Declared),
    ];

    private static ImmutableArray<RuleHit> Declared(SyntaxNode node, RuleContext context)
    {
        if (node is not PropertyDeclarationSyntax { Parent: TypeDeclarationSyntax owner } property || NamesFieldItself(property) || HasFixedLayout(owner))
            return [];

        var held = Written(property, owner).FirstOrDefault(field => context.Model is null || IsHeldBy(field, property, context));

        if (held is null)
            return [];

        if (context.Model is not null && !context.CompilesOrSkips(PolicyRule.ModernApi, LanguageFeature.FieldKeyword))
            return [];

        var name = held.Identifier.ValueText;
        var moved = held.Initializer is { } initial && !IsDefault(initial.Value) ? ", and move " + RuleGuards.Shown(initial) + " to the property" : "";

        return [new(name + " is used by " + property.Identifier.ValueText + " alone", "write field instead of " + name + " and delete its declaration" + moved)];
    }

    private static bool IsDefault(ExpressionSyntax initial) =>
        initial.Kind() is SyntaxKind.NullLiteralExpression or SyntaxKind.DefaultLiteralExpression or SyntaxKind.FalseLiteralExpression
        || initial is LiteralExpressionSyntax { Token.Value: 0 };

    private static bool NamesFieldItself(PropertyDeclarationSyntax property) => property.DescendantTokens()
        .Any(static token => token.ValueText is "field" or "nameof");

    private static bool HasFixedLayout(TypeDeclarationSyntax owner) => owner.AttributeLists
        .SelectMany(static list => list.Attributes)
        .Any(static attribute => attribute.Name.GetLastToken().ValueText is "Serializable" or "StructLayout" or "SerializableAttribute" or "StructLayoutAttribute");

    private static IEnumerable<VariableDeclaratorSyntax> Written(PropertyDeclarationSyntax property, TypeDeclarationSyntax owner) => owner.Members
        .OfType<FieldDeclarationSyntax>()
        .Where(IsPrivateState)
        .Select(static field => field.Declaration.Variables[0])
        .Where(field => property.DescendantNodes().Any(node => Writes(node, field.Identifier.ValueText)) && !PlainAccessors.Make(property, field.Identifier.ValueText));

    private static bool IsPrivateState(FieldDeclarationSyntax field) =>
        field is { AttributeLists.Count: 0, Declaration.Variables.Count: 1 }
        && field.Modifiers.All(static modifier => modifier.Kind() is SyntaxKind.PrivateKeyword or SyntaxKind.StaticKeyword);

    private static bool Writes(SyntaxNode node, string name)
    {
        var target = node switch
        {
            AssignmentExpressionSyntax write => write.Left,
            ArgumentSyntax argument when argument.RefKindKeyword.IsKind(SyntaxKind.RefKeyword) => argument.Expression,
            _ => null,
        };

        return target is IdentifierNameSyntax written && string.Equals(written.Identifier.ValueText, name, StringComparison.Ordinal);
    }

    private static bool IsHeldBy(VariableDeclaratorSyntax field, PropertyDeclarationSyntax property, RuleContext context) =>
        context.DeclaredBy(field) is IFieldSymbol held
        && Matches(held, context.DeclaredBy(property))
        && !IsSeenOutside(held, property, context);

    private static bool Matches(IFieldSymbol held, ISymbol? declared) =>
        declared is IPropertySymbol { RefKind: RefKind.None } shown
        && held.IsStatic == shown.IsStatic
        && SymbolEqualityComparer.Default.Equals(held.Type, shown.Type);

    private static bool IsSeenOutside(IFieldSymbol held, PropertyDeclarationSyntax property, RuleContext context) => held.ContainingType.DeclaringSyntaxReferences
        .SelectMany(part => part.GetSyntax(context.Token).DescendantNodes())
        .OfType<IdentifierNameSyntax>()
        .Where(name => string.Equals(name.Identifier.ValueText, held.Name, StringComparison.Ordinal))
        .Any(name => !name.Ancestors().Contains(property));
}
