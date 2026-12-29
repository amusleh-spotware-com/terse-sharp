using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class OpenMembers
{
    private const string Protected = "protected";

    private static readonly ImmutableArray<SyntaxKind> Kinds =
    [
        SyntaxKind.MethodDeclaration,
        SyntaxKind.PropertyDeclaration,
        SyntaxKind.IndexerDeclaration,
        SyntaxKind.EventDeclaration,
        SyntaxKind.EventFieldDeclaration,
        SyntaxKind.FieldDeclaration,
    ];

    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.Inheritance, Kinds, Judge)];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not MemberDeclarationSyntax { Parent: TypeDeclarationSyntax owner } member || owner is InterfaceDeclarationSyntax || Opening(member.Modifiers) is not { } word)
            return [];

        if (context.DeclaredBy(owner) is not INamedTypeSymbol type)
            return context.Model is null ? TypeFacts.Candidate : [];

        return IsDesigned(type, context) || IsNavigation(member, context)
            ? []
            : [new(NameOf(member) + " is " + word + ", which opens " + type.Name + " to derived classes", IsDisposal(member) && !Derivations.IsExtended(type, context) ? "write sealed on " + type.Name + " and release in Dispose() itself" : FixOf(word))];
    }

    private static bool IsNavigation(MemberDeclarationSyntax member, RuleContext context) =>
        context.DeclaredBy(member) is IPropertySymbol { IsVirtual: true, Type: { IsReferenceType: true, SpecialType: not SpecialType.System_String } } property
        && TypeFacts.IsStored(property);

    private static bool IsDisposal(MemberDeclarationSyntax member) =>
        member is MethodDeclarationSyntax { Identifier.ValueText: "Dispose", ParameterList.Parameters.Count: 1 };

    private static string? Opening(SyntaxTokenList modifiers) => modifiers switch
    {
        _ when modifiers.Any(SyntaxKind.OverrideKeyword) => null,
        _ when modifiers.Any(SyntaxKind.VirtualKeyword) => "virtual",
        _ when !modifiers.Any(SyntaxKind.ProtectedKeyword) => null,
        _ => modifiers.Any(SyntaxKind.AbstractKeyword) ? "protected abstract" : Protected,
    };

    private static bool IsDesigned(INamedTypeSymbol type, RuleContext context) =>
        TypeFacts.IsMarkup(type)
        || InheritanceRule.IsFoundByType(type)
        || IsAllowed(type, context);

    private static bool IsAllowed(INamedTypeSymbol type, RuleContext context) =>
        InheritanceRule.IsAllowed(type, context) || type.BaseType is { IsClosed: true };

    private static string NameOf(MemberDeclarationSyntax member) => member switch
    {
        MethodDeclarationSyntax method => method.Identifier.ValueText,
        PropertyDeclarationSyntax property => property.Identifier.ValueText,
        EventDeclarationSyntax raised => raised.Identifier.ValueText,
        BaseFieldDeclarationSyntax { Declaration.Variables: [var first, ..] } => first.Identifier.ValueText,
        _ => "the indexer",
    };

    private static string FixOf(string word) => word is Protected
        ? "make it private, or pass it to the class that needs it"
        : "take the step that varies as an interface or a delegate instead";
}
