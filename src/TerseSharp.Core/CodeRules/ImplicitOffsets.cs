using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ImplicitOffsets
{
    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (!node.DescendantNodes().OfType<IdentifierNameSyntax>().Any(static name => name.Identifier.ValueText is nameof(DateTimeOffset)))
            return [];

        return context.Model is null
            ? DateHits.Candidate
            : [.. node.DescendantNodes().OfType<ExpressionSyntax>().Where(IsValue).Select(value => Hit(value, context)).OfType<RuleHit>()];
    }

    private static bool IsValue(ExpressionSyntax expression) => expression switch
    {
        { Parent: CastExpressionSyntax } => false,
        { Parent: MemberAccessExpressionSyntax { Name: var name } } when ReferenceEquals(name, expression) => false,
        IdentifierNameSyntax or MemberAccessExpressionSyntax or InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax => true,
        _ => false,
    };

    private static RuleHit? Hit(ExpressionSyntax value, RuleContext context) =>
        IsConverted(value, context) && !RuleGuards.IsInQuery(value, context)
            ? DateEdges.Converted(value, context) ?? Guessed(value, context)
            : null;

    private static bool IsConverted(ExpressionSyntax value, RuleContext context) =>
        DateReads.IsDateTime(context.TypeOf(value)) && RuleGuards.IsNamed(DateReads.Unwrapped(context.ConvertedTypeOf(value)), "System.DateTimeOffset");

    private static RuleHit? Guessed(ExpressionSyntax value, RuleContext context)
    {
        if (DateClock.KindOf(DateReads.Origin(value, context), context) is not ClockKind.Unknown)
            return null;

        var shown = RuleGuards.Shown(value);

        return new($"converts {shown} to DateTimeOffset implicitly, which reads it as local time unless its kind is UTC", $"new DateTimeOffset(DateTime.SpecifyKind({shown}, DateTimeKind.Utc)) if it holds UTC") { At = value, Advisory = true };
    }
}
