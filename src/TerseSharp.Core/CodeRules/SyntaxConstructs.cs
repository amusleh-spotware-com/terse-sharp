using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SyntaxConstructs
{
    public static ImmutableArray<ConstructShape> Shapes { get; } =
    [
        ConstructShape.Plain("region", [SyntaxKind.CompilationUnit], Regions),
        ConstructShape.Plain("goto", [SyntaxKind.GotoStatement], static node =>
            [new("jumps with " + RuleGuards.Shown(node), "move the code to a method and return, or say it in the loop condition")]),
        new("dynamic", [SyntaxKind.IdentifierName], Dynamic),
    ];

    private static ImmutableArray<RuleHit> Regions(SyntaxNode node) => node.ContainsDirectives
        ?
        [
            .. node.DescendantTrivia(static within => within.ContainsDirectives)
                .Select(static trivia => trivia.GetStructure())
                .OfType<RegionDirectiveTriviaSyntax>()
                .Select(static region => new RuleHit("opens " + RuleGuards.Shown(region), "delete the region, and split the type if it needs headings") { At = region }),
        ]
        : [];

    private static ImmutableArray<RuleHit> Dynamic(SyntaxNode node, RuleContext context)
    {
        if (node is not IdentifierNameSyntax { Identifier.ValueText: "dynamic" } name)
            return [];

        if (context.Model is not null && (context.SymbolOf(name) is not IDynamicTypeSymbol || IsInDictatedSignature(name, context)))
            return [];

        return [new("uses dynamic", "name the type, or test the value with a type pattern")];
    }

    private static bool IsInDictatedSignature(SyntaxNode name, RuleContext context) => name.Ancestors()
        .TakeWhile(static ancestor => ancestor is not (BlockSyntax or ArrowExpressionClauseSyntax or EqualsValueClauseSyntax))
        .OfType<MemberDeclarationSyntax>()
        .FirstOrDefault() is { } member && ForcedMember.IsDictated(member, context);
}
