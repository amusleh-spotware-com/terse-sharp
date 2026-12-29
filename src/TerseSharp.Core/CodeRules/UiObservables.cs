using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal sealed record UiObservable(MemberDeclarationSyntax Member, TypeDeclarationSyntax Type, INamedTypeSymbol Owner, string Declared, string Generated);

internal static class UiObservables
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.UiCode, [SyntaxKind.FieldDeclaration, SyntaxKind.PropertyDeclaration], Untold)];

    private static ImmutableArray<RuleHit> Untold(SyntaxNode node, RuleContext context)
    {
        if (node is not MemberDeclarationSyntax { Parent: TypeDeclarationSyntax type } member || UiMarks.Find(member, "ObservableProperty") is not { } mark)
            return [];

        if (context.DeclaredBy(type) is not INamedTypeSymbol owner)
            return TypeFacts.Candidate;

        return RuleGuards.IsNamed(context.SymbolOf(mark)?.ContainingType, "CommunityToolkit.Mvvm.ComponentModel.ObservablePropertyAttribute") && !UiRaises.IsCentral(owner)
            ? [.. NamesOf(member).SelectMany(name => Judged(new UiObservable(member, type, owner, name, GeneratedFrom(name)), context))]
            : [];
    }

    private static IEnumerable<RuleHit> Judged(UiObservable source, RuleContext context) =>
        [.. UiDependants.Untold(source, context), .. UiCommands.Untold(source, context)];

    private static IEnumerable<string> NamesOf(MemberDeclarationSyntax member) => member switch
    {
        FieldDeclarationSyntax field => field.Declaration.Variables.Select(static variable => variable.Identifier.ValueText),
        PropertyDeclarationSyntax property => [property.Identifier.ValueText],
        _ => [],
    };

    private static string GeneratedFrom(string declared)
    {
        var bare = (declared.StartsWith("m_", StringComparison.Ordinal) ? declared.AsSpan(2) : declared).TrimStart('_');

        if (bare.IsEmpty)
            return declared;

        var first = char.ToUpperInvariant(bare[0]);

        return string.Concat(new ReadOnlySpan<char>(in first), bare[1..]);
    }
}
