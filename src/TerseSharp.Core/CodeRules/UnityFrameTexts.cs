using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UnityFrameTexts
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.Unity, [SyntaxKind.InterpolatedStringExpression, SyntaxKind.AddExpression, SyntaxKind.InvocationExpression], Built),
    ];

    private static ImmutableArray<RuleHit> Built(SyntaxNode node, RuleContext context)
    {
        if (!IsBuilt(node, context) || IsPart(node, context) || UnityFrames.NameAround(node, context) is not { } frame)
            return [];

        return [new("builds " + RuleGuards.Shown(node) + " on every " + frame, "build it only when a value in it changes, or append to a StringBuilder kept in a field") { Advisory = true }];
    }

    private static bool IsPart(SyntaxNode node, RuleContext context) => node.Ancestors()
        .TakeWhile(static outer => outer is ExpressionSyntax or InterpolationSyntax or ArgumentSyntax or BaseArgumentListSyntax)
        .Any(outer => IsBuilt(outer, context));

    private static bool IsBuilt(SyntaxNode node, RuleContext context) =>
        node is ExpressionSyntax text && IsJoined(text) && IsNewText(text, context);

    private static bool IsJoined(ExpressionSyntax text) => text switch
    {
        InterpolatedStringExpressionSyntax filled => filled.Contents.Any(static part => part is InterpolationSyntax),
        BinaryExpressionSyntax pair => pair.IsKind(SyntaxKind.AddExpression),
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: PredefinedTypeSyntax { Keyword.RawKind: (int)SyntaxKind.StringKeyword } } access } => access.Name.Identifier.ValueText is "Format" or "Concat" or "Join",
        _ => false,
    };

    private static bool IsNewText(ExpressionSyntax text, RuleContext context)
    {
        if (context.Model is null)
            return true;

        return context.TypeOf(text) is { SpecialType: SpecialType.System_String }
            && context.ConvertedTypeOf(text) is { SpecialType: SpecialType.System_String or SpecialType.System_Object }
            && !context.ConstantOf(text).HasValue;
    }
}
