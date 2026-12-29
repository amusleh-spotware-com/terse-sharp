using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SqlTextShapes
{
    private static readonly string[] Holders = ["System.Data.IDbCommand", "System.Data.Common.DbDataAdapter", "Dapper.CommandDefinition"];

    private static readonly FrozenSet<string> Callers = FrozenSet.Create(
        StringComparer.Ordinal,
        "Dapper.SqlMapper",
        "Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions",
        "Microsoft.EntityFrameworkCore.RelationalQueryableExtensions");

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SecurityBasics, [SyntaxKind.SimpleAssignmentExpression, SyntaxKind.AddAssignmentExpression], Assigned),
        new(PolicyRule.SecurityBasics, [SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression], Created),
        new(PolicyRule.SecurityBasics, [SyntaxKind.InvocationExpression], Called),
    ];

    private static ImmutableArray<RuleHit> Assigned(SyntaxNode node, RuleContext context)
    {
        if (node is not AssignmentExpressionSyntax { Right: not LiteralExpressionSyntax } assignment || CallSyntax.NameOf(assignment.Left) is not "CommandText")
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return context.SymbolOf(assignment.Left) is { ContainingType: { } owner } && HoldsSql(owner) ? Judged(assignment.Right, null, context) : [];
    }

    private static ImmutableArray<RuleHit> Created(SyntaxNode node, RuleContext context)
    {
        if (!IsHolderName(CreatedTypes.NameOf(node)) || CallArguments.ListOf(node) is not [{ Expression: not LiteralExpressionSyntax }, ..])
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return context.SymbolOf(node) is IMethodSymbol target && HoldsSql(target.ContainingType)
            ? Judged(CallArguments.Find(node, target, "cmdText", "commandText", "selectCommandText"), null, context)
            : [];
    }

    private static ImmutableArray<RuleHit> Called(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments.Count: > 0 } call || !IsCallerName(CallSyntax.NameOf(call.Expression)))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return context.SymbolOf(call) is IMethodSymbol target && TakesPlainSql(target)
            ? Judged(CallArguments.Find(call, target, "sql"), target, context)
            : [];
    }

    private static ImmutableArray<RuleHit> Judged(ExpressionSyntax? text, IMethodSymbol? caller, RuleContext context) =>
        text is not null && BuiltText.Outside(text, context).FirstOrDefault(part => IsCarried(part, context)) is { } joined
            ? [new("joins " + joined.Shown + " into SQL text", SqlFixes.Repair(joined, caller))]
            : [];

    private static bool IsCarried(JoinedText part, RuleContext context) =>
        !part.IsFragment && !(part.IsIdentifier && context.SymbolOf(OperandSyntax.Stripped(part.Value)) is IPropertySymbol);

    private static bool TakesPlainSql(IMethodSymbol target) =>
        Callers.Contains(RuleGuards.FullName(target.ContainingType))
        && target.Parameters.Any(static parameter => parameter is { Name: "sql", Type.SpecialType: SpecialType.System_String });

    private static bool HoldsSql(INamedTypeSymbol type) => Holders.Any(holder => RuleGuards.IsOrDerivesFrom(type, holder));

    private static bool IsHolderName(string name) =>
        name.EndsWith("Command", StringComparison.Ordinal) || name.EndsWith("DataAdapter", StringComparison.Ordinal) || name is "CommandDefinition";

    private static bool IsCallerName(string name) =>
        name.StartsWith("Query", StringComparison.Ordinal) || name.StartsWith("Execute", StringComparison.Ordinal) || name.Contains("Raw", StringComparison.Ordinal);
}

internal static class SqlFixes
{
    public static string Repair(JoinedText joined, IMethodSymbol? caller) => (joined.IsIdentifier, caller) switch
    {
        (true, _) => "a table or column name cannot be a parameter: choose " + joined.Shown + " in a switch over the allowed names",
        (_, null) => "write @" + joined.Slot + " in its place, without quotes, and add the value to Parameters",
        (_, { ContainingType.Name: "SqlMapper" }) => "write @" + joined.Slot + " in its place, without quotes, and pass new { " + joined.Slot + " = " + joined.Shown + " }",
        (_, { } raw) => "call " + Parameterized(raw) + " with one interpolated string and no quotes around " + joined.Shown + ", which sends it as a parameter",
    };

    private static string Parameterized(IMethodSymbol raw)
    {
        var name = raw.Name.Replace("Raw", "", StringComparison.Ordinal);

        return raw.ContainingType.GetMembers(name).IsEmpty ? raw.Name.Replace("Raw", "Interpolated", StringComparison.Ordinal) : name;
    }
}
