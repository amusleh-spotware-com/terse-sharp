using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class KindUnions
{
    private const int ShownNames = 4;

    private static readonly FrozenSet<string> WireAttributes = FrozenSet.Create(
        StringComparer.Ordinal,
        [
            "DataContractAttribute", "DataMemberAttribute", "ProtoContractAttribute", "ProtoMemberAttribute", "TableAttribute", "ColumnAttribute", "KeyAttribute",
            "JsonPropertyNameAttribute", "JsonPropertyAttribute", "XmlRootAttribute", "XmlTypeAttribute", "XmlElementAttribute", "XmlAttributeAttribute",
        ]);

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ClosedByDefault, [SyntaxKind.ClassDeclaration, SyntaxKind.RecordDeclaration], Judge),
    ];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not TypeDeclarationSyntax type || !Names(type).Any(IsTag))
            return [];

        if (context.Model is null)
            return TypeFacts.Candidate;

        if (context.DeclaredBy(type) is not INamedTypeSymbol symbol || !TypeFacts.IsFirstPart(symbol, type))
            return [];

        IPropertySymbol[] stored = [.. symbol.GetMembers().OfType<IPropertySymbol>().Where(static property => !property.IsStatic && TypeFacts.IsStored(property))];

        return IsWire(symbol, stored) || Tag(stored) is not { } tag ? [] : Paired(symbol, tag, stored, context);
    }

    private static ImmutableArray<RuleHit> Paired(INamedTypeSymbol type, IPropertySymbol tag, IPropertySymbol[] stored, RuleContext context)
    {
        IPropertySymbol[] payload = [.. stored.Where(property => !SymbolEqualityComparer.Default.Equals(property, tag))];
        string[] optional = [.. payload.Select(static property => property.Name)];

        return payload.Length >= 2 && Array.TrueForAll(payload, IsOptional) && context.CompilesOrSkips(PolicyRule.ClosedByDefault, LanguageFeature.ClosedType)
            ? [new(type.Name + " pairs " + tag.Name + " with the nullable " + Listed(optional), "write closed record " + type.Name + " with one sealed record for each " + tag.Type.Name + " (" + Listed(ValuesOf(tag.Type)) + "), or a union") { Advisory = true }]
            : [];
    }

    private static IEnumerable<string> Names(TypeDeclarationSyntax type) => type.Members
        .OfType<PropertyDeclarationSyntax>()
        .Select(static property => property.Identifier.ValueText)
        .Concat(type is RecordDeclarationSyntax { ParameterList.Parameters: var parameters } ? parameters.Select(static parameter => parameter.Identifier.ValueText) : []);

    private static bool IsTag(string name) => name is "Kind" or "Type";

    private static bool IsOptional(IPropertySymbol property) =>
        property.NullableAnnotation is NullableAnnotation.Annotated || property.Type.OriginalDefinition.SpecialType is SpecialType.System_Nullable_T;

    private static IPropertySymbol? Tag(IPropertySymbol[] stored) => Array.Find(stored, static property =>
        IsTag(property.Name) && property.Type is INamedTypeSymbol { TypeKind: TypeKind.Enum, DeclaringSyntaxReferences: [_, ..] });

    private static bool IsWire(INamedTypeSymbol type, IPropertySymbol[] stored) => stored
        .Prepend<ISymbol>(type)
        .SelectMany(static symbol => symbol.GetAttributes())
        .Any(static attribute => attribute.AttributeClass is { Name: var name } && WireAttributes.Contains(name));

    private static string[] ValuesOf(ITypeSymbol type) => [.. type.GetMembers().OfType<IFieldSymbol>().Where(static field => field.IsConst).Select(static field => field.Name)];

    private static string Listed(string[] names) => names.Length <= ShownNames
        ? string.Join(", ", names)
        : string.Join(", ", names.Take(ShownNames)) + ", ...";
}
