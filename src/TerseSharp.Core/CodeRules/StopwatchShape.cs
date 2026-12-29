using System.Collections.Immutable;
using System.Diagnostics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class StopwatchShape
{
    private const string Owner = "System.Diagnostics.Stopwatch";

    public static CodeRule Rule { get; } = new(PolicyRule.PerCallFactory, [SyntaxKind.InvocationExpression], Judge);

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [] } start || CallSyntax.NameOf(start.Expression) is not nameof(Stopwatch.StartNew) || LocalUses.VariableOf(start) is not { } variable)
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return IsStopwatch(start, context) && FixOf(variable, LocalUses.UsesOf(variable, context)) is { } fix
            ? [new("allocates a Stopwatch that is read in one place", fix)]
            : [];
    }

    private static bool IsStopwatch(InvocationExpressionSyntax start, RuleContext context) =>
        RuleGuards.IsNamed(context.TypeOf(start), Owner) && context.Resolves(Owner, nameof(Stopwatch.GetElapsedTime));

    private static string? FixOf(VariableDeclaratorSyntax variable, ImmutableArray<IdentifierNameSyntax> uses)
    {
        string[] members = [.. uses.Select(MemberOf)];
        string[] reads = [.. members.Where(static member => member is nameof(Stopwatch.Elapsed) or nameof(Stopwatch.ElapsedMilliseconds))];
        var stops = members.Count(static member => member is nameof(Stopwatch.Stop));

        if (reads is not [var read] || stops + 1 != members.Length)
            return null;

        var name = variable.Identifier.ValueText;
        var elapsed = "Stopwatch.GetElapsedTime(" + name + ")";

        return "var " + name + " = Stopwatch.GetTimestamp(), then " + (read is nameof(Stopwatch.Elapsed) ? elapsed : "(long)" + elapsed + ".TotalMilliseconds") + (stops > 0 ? " where it is stopped" : "");
    }

    private static string MemberOf(IdentifierNameSyntax use) => use.Parent is MemberAccessExpressionSyntax access ? access.Name.Identifier.ValueText : "";
}
