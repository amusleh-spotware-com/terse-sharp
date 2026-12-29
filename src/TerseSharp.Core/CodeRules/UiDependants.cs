using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UiDependants
{
    public static IEnumerable<RuleHit> Untold(UiObservable source, RuleContext context) => source.Type.Members
        .OfType<PropertyDeclarationSyntax>()
        .Where(property => IsComputed(property) && Reads(property, source, context))
        .Select(static property => property.Identifier.ValueText)
        .Where(name => !UiCommands.IsGuard(source.Type, name) && !UiRaises.Tells(source, name))
        .Select(name => new RuleHit(name + " is not told when " + source.Generated + " changes", "add [NotifyPropertyChangedFor(nameof(" + name + "))] to " + source.Declared) { Advisory = true });

    public static bool Reads(SyntaxNode body, UiObservable source, RuleContext context) => body
        .DescendantNodes()
        .OfType<IdentifierNameSyntax>()
        .Any(name => IsSource(name.Identifier.ValueText, source) && IsOwnRead(name) && IsMember(context.SymbolOf(name), source.Owner));

    private static bool IsComputed(PropertyDeclarationSyntax property) =>
        property.Modifiers.Any(SyntaxKind.PublicKeyword) && (property.ExpressionBody is not null || HasOnlyGetter(property.AccessorList));

    private static bool HasOnlyGetter(AccessorListSyntax? accessors) =>
        accessors is { Accessors: [var getter] } && getter.IsKind(SyntaxKind.GetAccessorDeclaration) && HasBody(getter);

    private static bool HasBody(AccessorDeclarationSyntax accessor) => accessor.Body is not null || accessor.ExpressionBody is not null;

    private static bool IsSource(string name, UiObservable source) =>
        name.Equals(source.Generated, StringComparison.Ordinal) || name.Equals(source.Declared, StringComparison.Ordinal);

    private static bool IsOwnRead(IdentifierNameSyntax name) => name.Parent switch
    {
        MemberAccessExpressionSyntax access when access.Name == name => access.Expression is ThisExpressionSyntax,
        AssignmentExpressionSyntax set when set.Left == name => false,
        MemberBindingExpressionSyntax or NameColonSyntax => false,
        _ => !UnityTypes.IsNameOnly(name),
    };

    private static bool IsMember(ISymbol? symbol, INamedTypeSymbol owner) => symbol is null
        || (symbol is IFieldSymbol or IPropertySymbol && SymbolEqualityComparer.Default.Equals(symbol.ContainingType, owner));
}
