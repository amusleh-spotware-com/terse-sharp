using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LostKinds
{
    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not MemberAccessExpressionSyntax read || !ReadsUtc(read.Expression) || DateReads.Property(read, nameof(DateTimeOffset.DateTime), context) is null)
            return [];

        var now = RuleGuards.Shown(read.Expression);

        return DateHits.Outside(node, context, new($"drops the UTC kind of {now}", now + ".UtcDateTime"));
    }

    private static bool ReadsUtc(ExpressionSyntax value) => value switch
    {
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: nameof(DateTimeOffset.UtcNow) } => true,
        InvocationExpressionSyntax call => StringCalls.NameOf(call) is nameof(TimeProvider.GetUtcNow),
        _ => false,
    };
}
