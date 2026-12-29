using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class TypeFacts
{
    private static readonly ConcurrentDictionary<string, FileGlob> Globs = new(StringComparer.Ordinal);

    private static readonly string[] MarkupSuffixes = [".xaml.cs", ".axaml.cs", ".razor.cs", ".g.i.cs", "_razor.g.cs"];

    public static ImmutableArray<RuleHit> Candidate { get; } = [new("", "")];

    public static string Header(TypeDeclarationSyntax type, string modifier)
    {
        string[] words =
        [
            .. type.Modifiers.Where(static word => !word.IsKind(SyntaxKind.PartialKeyword) && !word.IsKind(SyntaxKind.AbstractKeyword)).Select(static word => word.ValueText),
            modifier,
            .. type.Modifiers.Where(static word => word.IsKind(SyntaxKind.PartialKeyword)).Select(static word => word.ValueText),
            Word(type),
            type.Identifier.ValueText + type.TypeParameterList?.ToString(),
        ];

        return string.Join(' ', words);
    }

    public static string Word(TypeDeclarationSyntax type) => type is RecordDeclarationSyntax ? "record" : "class";

    public static string Word(INamedTypeSymbol type) => type.IsRecord ? "record" : "class";

    public static bool IsFirstPart(INamedTypeSymbol symbol, SyntaxNode type) =>
        symbol.DeclaringSyntaxReferences is [var first, ..] && first.SyntaxTree == type.SyntaxTree && first.Span == type.Span;

    public static bool IsVisibleOutside(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (current.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal))
                return false;
        }

        return true;
    }

    public static bool IsStored(IPropertySymbol property) => property.ContainingType
        .GetMembers()
        .OfType<IFieldSymbol>()
        .Any(field => SymbolEqualityComparer.Default.Equals(field.AssociatedSymbol, property));

    public static bool IsMarkup(INamedTypeSymbol type) => type.DeclaringSyntaxReferences.Any(static part =>
        Array.Exists(MarkupSuffixes, suffix => part.SyntaxTree.FilePath.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
        && part.GetSyntax() is TypeDeclarationSyntax declared
        && declared.Modifiers.Any(SyntaxKind.PartialKeyword));

    public static bool IsListed(INamedTypeSymbol type, ImmutableArray<string> globs) =>
        globs.Any(glob => IsLike(glob, type.Name) || IsLike(glob, RuleGuards.FullName(type)));

    public static bool IsLike(string glob, string name) => Globs.GetOrAdd(glob, FileGlob.Compile).Matches(name);
}
