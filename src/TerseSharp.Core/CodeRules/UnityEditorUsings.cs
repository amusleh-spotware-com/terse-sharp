using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UnityEditorUsings
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.Unity, [SyntaxKind.UsingDirective], Unguarded) { Syntactic = true },
    ];

    private static ImmutableArray<RuleHit> Unguarded(SyntaxNode node, RuleContext context)
    {
        if (node is not UsingDirectiveSyntax { Name: { } space } || space.GetFirstToken().ValueText is not "UnityEditor")
            return [];

        if (IsEditorCode(context) || IsConditional(node, context))
            return [];

        return [new("using " + RuleGuards.Shown(space) + " outside #if UNITY_EDITOR breaks the player build", "wrap it and the code that uses it in #if UNITY_EDITOR, or move the file to an Editor folder") { Advisory = true }];
    }

    private static bool IsEditorCode(RuleContext context) =>
        context.IsTest
        || context.Project?.AssemblyName.Contains("Editor", StringComparison.Ordinal) is true
        || IsEditorFolder(Path.GetDirectoryName(context.Path.AsSpan()));

    private static bool IsEditorFolder(ReadOnlySpan<char> folder)
    {
        foreach (var range in folder.SplitAny('/', '\\'))
        {
            var part = folder[range];

            if (part.StartsWith("Edit", StringComparison.OrdinalIgnoreCase) || part.StartsWith("Test", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static bool IsConditional(SyntaxNode import, RuleContext context) => import.SyntaxTree.GetRoot(context.Token)
        .DescendantNodes(descendIntoTrivia: true)
        .OfType<IfDirectiveTriviaSyntax>()
        .Any(start => IsAround(start, import));

    private static bool IsAround(IfDirectiveTriviaSyntax start, SyntaxNode import)
    {
        var branches = start.GetRelatedDirectives();

        return start.SpanStart < import.SpanStart
            && branches[^1].SpanStart > import.SpanStart
            && branches.OfType<ConditionalDirectiveTriviaSyntax>().Any(static branch => branch.Condition.ToString().Contains("UNITY_EDITOR", StringComparison.Ordinal));
    }
}
