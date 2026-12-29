using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class KindlessTimes
{
    private const int DateParts = 3;

    private static readonly FrozenSet<string> Created = FrozenSet.Create(StringComparer.Ordinal, nameof(DateTime));

    private static readonly FrozenSet<string> Settling = FrozenSet.Create(StringComparer.Ordinal, nameof(DateTimeKind), nameof(TimeSpan), nameof(TimeZoneInfo));

    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not BaseObjectCreationExpressionSyntax { ArgumentList.Arguments.Count: > 5 } creation || !DateCreations.MayCreate(creation, Created))
            return [];

        return context.Model is null ? DateHits.Candidate : DateHits.Outside(node, context, Hit(creation, context));
    }

    private static RuleHit? Hit(BaseObjectCreationExpressionSyntax creation, RuleContext context) =>
        LacksKind(context.SymbolOf(creation)) && !IsDayEdge(creation, context) && !IsSettled(creation, context)
            ? new("makes a DateTime with an hour but no kind, so nothing says whether it is UTC or local", DateCreations.With(creation, "DateTimeKind.Utc") + ", or DateTimeKind.Local for local time") { Advisory = true }
            : null;

    private static bool IsDayEdge(BaseObjectCreationExpressionSyntax creation, RuleContext context) =>
        DayEnds.IsLastSecond(creation, context)
        || DateCreations.ArgumentsOf(creation).Skip(DateParts).All(argument => DateNumbers.ValueOf(argument.Expression, context) is 0);

    private static bool LacksKind(ISymbol? constructor) =>
        constructor is IMethodSymbol { ContainingType.SpecialType: SpecialType.System_DateTime, Parameters: var parameters }
        && parameters.Any(static parameter => parameter.Name is "hour")
        && !parameters.Any(static parameter => parameter.Name is "kind" or "calendar");

    private static bool IsSettled(BaseObjectCreationExpressionSyntax creation, RuleContext context) =>
        creation.Parent is ArgumentSyntax { Parent: ArgumentListSyntax list }
        && list.Arguments.Any(argument => context.TypeOf(argument.Expression) is { ContainingNamespace.Name: "System" } type && Settling.Contains(type.Name));
}
