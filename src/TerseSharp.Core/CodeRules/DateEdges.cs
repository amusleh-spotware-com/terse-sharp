using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class DateEdges
{
    public static RuleHit? Converted(ExpressionSyntax value, RuleContext context) =>
        Edge(value, nameof(DateTime.MinValue), "east", context) ?? Edge(value, nameof(DateTime.MaxValue), "west", context);

    private static RuleHit? Edge(ExpressionSyntax value, string name, string side, RuleContext context) =>
        DateReads.Property(value, name, context) is { } edge
            ? new($"converts {RuleGuards.Shown(edge)} by the local offset, which throws {side} of UTC", "DateTimeOffset." + name) { At = value }
            : null;
}
