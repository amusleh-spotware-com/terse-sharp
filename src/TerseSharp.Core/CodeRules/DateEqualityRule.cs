using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core.CodeRules;

internal static class DateEqualityRule
{
    private static readonly ImmutableArray<SyntaxKind> Equalities = [SyntaxKind.EqualsExpression, SyntaxKind.NotEqualsExpression];

    private static readonly ImmutableArray<SyntaxKind> Pairs =
    [
        .. Equalities,
        SyntaxKind.LessThanExpression,
        SyntaxKind.LessThanOrEqualExpression,
        SyntaxKind.GreaterThanExpression,
        SyntaxKind.GreaterThanOrEqualExpression,
        SyntaxKind.SubtractExpression,
    ];

    private static readonly ImmutableArray<SyntaxKind> Creations = [SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression];

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        Judged(Pairs, MixedClocks.Judge),
        Judged(Equalities, ClockEquality.Judge),
        Judged([SyntaxKind.SubtractExpression], ClockDurations.Judge),
        Judged([SyntaxKind.InvocationExpression], ClockConversions.Judge),
        Judged([SyntaxKind.InvocationExpression], DayEnds.JudgeCall),
        Judged(Creations, DayEnds.JudgeCreation),
        Judged(Creations, OffsetCreations.Judge),
        Judged(Creations, KindlessTimes.Judge),
        Judged(Creations, TickSpans.Judge),
        Judged([SyntaxKind.SimpleMemberAccessExpression], LostKinds.Judge),
        Judged([SyntaxKind.SimpleMemberAccessExpression], ZoneOffsets.Judge),
        Judged([SyntaxKind.SimpleMemberAccessExpression], PartialSpans.Judge),
        Judged([SyntaxKind.CompilationUnit], ImplicitOffsets.Judge),
    ];

    private static CodeRule Judged(ImmutableArray<SyntaxKind> kinds, Func<SyntaxNode, RuleContext, ImmutableArray<RuleHit>> judge) =>
        new(PolicyRule.DateEqualityAndZones, kinds, judge);
}
