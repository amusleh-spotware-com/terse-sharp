using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class MemberSpacingRule
{
    public const string Compact = "compact";

    public static ImmutableArray<CodeRule> Rules { get; } =
        [new(PolicyRule.MemberSpacing, [SyntaxKind.ClassDeclaration, SyntaxKind.StructDeclaration, SyntaxKind.RecordDeclaration, SyntaxKind.RecordStructDeclaration], Judge) { Syntactic = true }];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not TypeDeclarationSyntax { Members: [_, _, ..] members })
            return [];

        var compact = context.Settings(PolicyRule.MemberSpacing, Compact);

        return
        [
            .. members.Zip(members.Skip(1))
                .Where(pair => !IsSpaced(pair.Second) && !(IsCompact(pair.First, compact) && IsCompact(pair.Second, compact)))
                .Select(static pair => new RuleHit("starts on the line after the member above it", "put one blank line between the two members") { At = pair.Second }),
        ];
    }

    private static bool IsSpaced(MemberDeclarationSyntax member)
    {
        var startsLine = true;

        foreach (var trivia in member.GetLeadingTrivia().Where(static trivia => !trivia.IsKind(SyntaxKind.WhitespaceTrivia)))
        {
            var endsLine = trivia.IsKind(SyntaxKind.EndOfLineTrivia);

            if (trivia.IsDirective || (startsLine && endsLine))
                return true;

            startsLine = endsLine || trivia.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia);
        }

        return false;
    }

    private static bool IsCompact(MemberDeclarationSyntax member, ImmutableArray<string> compact) =>
        member is FieldDeclarationSyntax { Declaration: { Type: var type, Variables: [{ Initializer: null }] } } && compact.Contains(NameOf(type));

    private static string NameOf(TypeSyntax type) => type switch
    {
        SimpleNameSyntax name => name.Identifier.ValueText,
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        _ => type.ToString(),
    };
}
