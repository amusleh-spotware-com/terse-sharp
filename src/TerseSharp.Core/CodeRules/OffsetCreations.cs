using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class OffsetCreations
{
    private static readonly FrozenSet<string> Offsets = FrozenSet.Create(StringComparer.Ordinal, nameof(DateTimeOffset));

    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: [{ Expression: MemberAccessExpressionSyntax or InvocationExpressionSyntax }, ..] } creation || !DateCreations.MayCreate(creation, Offsets))
            return [];

        return context.Model is null ? DateHits.Candidate : DateHits.Outside(node, context, Hit(creation, context));
    }

    private static RuleHit? Hit(BaseObjectCreationExpressionSyntax creation, RuleContext context)
    {
        if (!RuleGuards.IsNamed(context.TypeOf(creation), "System.DateTimeOffset"))
            return null;

        return creation.ArgumentList?.Arguments switch
        {
            [var edge] => DateEdges.Converted(edge.Expression, context),
            [var date, var offset] => Shifted(date.Expression, offset.Expression, context),
            _ => null,
        };
    }

    private static RuleHit? Shifted(ExpressionSyntax date, ExpressionSyntax offset, RuleContext context) =>
        DateClock.MayRead(date) && DateClock.KindOf(date, context) is ClockKind.Local && IsZero(context.SymbolOf(offset))
            ? new($"gives {RuleGuards.Shown(date)}, a local time, the offset zero, which throws outside UTC", $"new DateTimeOffset({DateClock.Swapped(date)}, {RuleGuards.Shown(offset)})")
            : null;

    private static bool IsZero(ISymbol? offset) => offset is IFieldSymbol { Name: nameof(TimeSpan.Zero), ContainingType.Name: nameof(TimeSpan) };
}
