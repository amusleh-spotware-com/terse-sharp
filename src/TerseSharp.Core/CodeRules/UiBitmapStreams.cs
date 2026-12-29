using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UiBitmapStreams
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.UiCode, [SyntaxKind.SimpleAssignmentExpression], ReadLate)];

    private static ImmutableArray<RuleHit> ReadLate(SyntaxNode node, RuleContext context)
    {
        if (node is not AssignmentExpressionSyntax { Left: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "StreamSource", Expression: IdentifierNameSyntax image }, Right: IdentifierNameSyntax stream })
            return [];

        if (context.Model is null)
            return TypeFacts.Candidate;

        return UiBitmaps.IsImage(image, context) && IsClosed(stream) && Outlives(image, context)
            ? [new(image + " reads " + stream + " after the using has closed it", "set " + image + ".CacheOption = BitmapCacheOption.OnLoad before EndInit()")]
            : [];
    }

    private static bool IsClosed(IdentifierNameSyntax stream) =>
        LocalOrigins.DeclaredOnce(stream)?.Parent?.Parent is UsingStatementSyntax or LocalDeclarationStatementSyntax { UsingKeyword.RawKind: (int)SyntaxKind.UsingKeyword };

    private static bool Outlives(IdentifierNameSyntax image, RuleContext context)
    {
        if (UiSyntax.CreatedLocal(image) is not { } created)
            return false;

        var uses = LocalUses.UsesOf(created, context);

        return uses.Any(static use => UiBitmaps.MemberOf(use) is "BeginInit") && uses.Any(Leaves) && !uses.Any(IsLoadedAtOnce);
    }

    private static bool Leaves(IdentifierNameSyntax use) =>
        use.Parent is ReturnStatementSyntax || (use.Parent is AssignmentExpressionSyntax set && set.Right == use);

    private static bool IsLoadedAtOnce(IdentifierNameSyntax use) =>
        UiBitmaps.MemberOf(use) is "CacheOption"
        && use.Parent?.Parent is AssignmentExpressionSyntax set
        && CallSyntax.NameOf(set.Right) is not ("Default" or "OnDemand" or "None");
}
