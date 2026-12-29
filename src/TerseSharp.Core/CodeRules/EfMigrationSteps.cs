using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class EfMigrationSteps
{
    private const string Table = "table";

    private const string Column = "name";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.EfCore, [SyntaxKind.InvocationExpression], Dropped),
        new(PolicyRule.EfCore, [SyntaxKind.InvocationExpression], Narrowed),
    ];

    private static ImmutableArray<RuleHit> Dropped(SyntaxNode node, RuleContext context)
    {
        if (StepOf(node, "DropColumn") is not { } drop || AddedFor(drop) is not { } added)
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        var (column, table, other) = (EfColumns.Text(drop, Column, 0), EfColumns.Text(drop, Table, 1), EfColumns.Text(added, Column, 0));

        return FileOrigin.IsMigration(node.AncestorsAndSelf().Last(), context)
            ? [new("drops " + table + "." + column + " and adds " + table + "." + other + " of the same type, which deletes the stored values if this is a rename", $"for a rename: migrationBuilder.RenameColumn(name: \"{column}\", table: \"{table}\", newName: \"{other}\")") { Advisory = true }]
            : [];
    }

    private static ImmutableArray<RuleHit> Narrowed(SyntaxNode node, RuleContext context)
    {
        if (StepOf(node, "AlterColumn") is not { } alter || !EfColumns.IsNarrowed(alter))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        var (type, old) = (EfColumns.Text(alter, "type"), EfColumns.Text(alter, "oldType"));

        return FileOrigin.IsMigration(node.AncestorsAndSelf().Last(), context)
            ? [new(EfColumns.Text(alter, Table, 1) + "." + EfColumns.Text(alter, Column, 0) + " shrinks from " + old + " to " + type + ", so a stored value that does not fit is cut or stops the migration", "check or convert the stored values before this step, or keep " + old) { Advisory = true }]
            : [];
    }

    private static InvocationExpressionSyntax? StepOf(SyntaxNode node, string name) => node is InvocationExpressionSyntax call
        && string.Equals(CallSyntax.NameOf(call.Expression), name, StringComparison.Ordinal)
        && call.FirstAncestorOrSelf<MethodDeclarationSyntax>() is { Identifier.ValueText: "Up" }
            ? call
            : null;

    private static InvocationExpressionSyntax? AddedFor(InvocationExpressionSyntax drop)
    {
        var up = drop.FirstAncestorOrSelf<MethodDeclarationSyntax>();

        if (up?.Parent is not { } migration || Calls(up, "Sql").Any())
            return null;

        var added = Calls(migration, "AddColumn").Where(add => Same(add, drop, Table, 1)).ToArray();
        var restored = added.FirstOrDefault(add => !up.Span.Contains(add.Span) && Same(add, drop, Column, 0));

        return restored is null ? null : added.FirstOrDefault(add => up.Span.Contains(add.Span) && string.Equals(TypeOf(add), TypeOf(restored), StringComparison.Ordinal));
    }

    private static IEnumerable<InvocationExpressionSyntax> Calls(SyntaxNode scope, string name) => scope
        .DescendantNodes()
        .OfType<InvocationExpressionSyntax>()
        .Where(call => string.Equals(CallSyntax.NameOf(call.Expression), name, StringComparison.Ordinal));

    private static bool Same(InvocationExpressionSyntax add, InvocationExpressionSyntax drop, string argument, int at) =>
        EfColumns.Text(drop, argument, at) is { } value && string.Equals(EfColumns.Text(add, argument, at), value, StringComparison.Ordinal);

    private static string TypeOf(InvocationExpressionSyntax add) =>
        add.Expression is MemberAccessExpressionSyntax { Name: GenericNameSyntax { TypeArgumentList: var types } } ? types.ToString() : "";
}
