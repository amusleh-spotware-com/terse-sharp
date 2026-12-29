using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class EfSqlTexts
{
    private static readonly FrozenSet<string> Senders = FrozenSet.Create(
        StringComparer.Ordinal,
        "FromSql", "FromSqlInterpolated", "SqlQuery", "ExecuteSql", "ExecuteSqlAsync", "ExecuteSqlInterpolated", "ExecuteSqlInterpolatedAsync");

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.EfCore, [SyntaxKind.InvocationExpression], Misplaced),
    ];

    private static ImmutableArray<RuleHit> Misplaced(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: InterpolatedStringExpressionSyntax sql }, ..] } call || !Senders.Contains(CallSyntax.NameOf(call.Expression)))
            return [];

        var holes = SqlHoles.Within(sql);

        if (holes.IsEmpty)
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return EfNames.IsEf(context.SymbolOf(call)) ? [.. holes.Select(hole => FaultOf(hole, context)).OfType<RuleHit>()] : [];
    }

    private static RuleHit? FaultOf(SqlHole hole, RuleContext context) => hole.Mode switch
    {
        SqlMode.Quoted => new(Shown(hole) + " sits inside quotes, so the database reads the parameter name as text and never gets the value", Unquoted(hole)) { At = hole.Hole },
        SqlMode.Plain when hole.IsWholeList && IsList(hole.Hole.Expression, context) => new("IN (...) gets " + Shown(hole) + " as one parameter, not as a list", "filter in LINQ, where " + Shown(hole) + ".Contains(row.Id) becomes a list the database reads") { At = hole.Hole },
        SqlMode.Plain when hole.IsSortKey => new("ORDER BY " + Shown(hole) + " sorts by a parameter, which is the same for every row", "write the column name into the SQL text, one text per allowed column, or sort in LINQ with OrderBy") { At = hole.Hole },
        _ => null,
    };

    private static string Shown(SqlHole hole) => RuleGuards.Shown(hole.Hole.Expression);

    private static bool IsList(ExpressionSyntax value, RuleContext context) => context.TypeOf(value) switch
    {
        { SpecialType: SpecialType.System_String } => false,
        IArrayTypeSymbol { ElementType.SpecialType: SpecialType.System_Byte } => false,
        var type => RuleGuards.IsOrDerivesFrom(type, "System.Collections.IEnumerable"),
    };

    private static string Unquoted(SqlHole hole)
    {
        var open = hole.Before.LastIndexOf('\'');
        var close = hole.After.IndexOf('\'', StringComparison.Ordinal);

        return open < 0 || close < 0
            ? "build the whole text as one value and drop the quotes"
            : "drop the quotes and write {" + Leading(hole.Before[(open + 1)..]) + ValueShapes.Grouped(hole.Hole.Expression) + Trailing(hole.After[..close]) + "}";
    }

    private static string Leading(string text) => text is "" ? "" : "\"" + text + "\" + ";

    private static string Trailing(string text) => text is "" ? "" : " + \"" + text + "\"";
}
