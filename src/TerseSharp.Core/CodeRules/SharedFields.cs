using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal readonly record struct TableCall(ExpressionSyntax Table, SeparatedSyntaxList<ArgumentSyntax> Arguments)
{
    public ExpressionSyntax Key => Arguments[0].Expression;

    public static TableCall? Parse(StatementSyntax? statement, string verb) =>
        statement is ExpressionStatementSyntax { Expression: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access, ArgumentList.Arguments: [_, ..] arguments } }
        && IsVerb(access.Name.Identifier.ValueText, verb)
            ? new TableCall(access.Expression, arguments)
            : null;

    public bool IsSameEntry(TableCall other) => ValueShapes.Same(Table, other.Table) && ValueShapes.Same(Key, other.Key) && RuleGuards.IsRepeatable(Key);

    private static bool IsVerb(string name, string verb) =>
        string.Equals(name, verb, StringComparison.Ordinal) || string.Equals(name, "Try" + verb, StringComparison.Ordinal);
}

internal static class SharedFields
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SuspiciousCode, [SyntaxKind.CoalesceAssignmentExpression], TornFill),
        new(PolicyRule.SuspiciousCode, [SyntaxKind.ExpressionStatement], ReplaceGap),
    ];

    private static ImmutableArray<RuleHit> TornFill(SyntaxNode node, RuleContext context)
    {
        if (node is not AssignmentExpressionSyntax fill)
            return [];

        if (context.Model is not null && !(IsNullableValue(context.SymbolOf(fill.Left)) && IsUnguarded(fill.Left, context)))
            return [];

        return [new(RuleGuards.Shown(fill.Left) + " is a two-part value that two threads can fill at once", "hold it in a Lazy<T>, or fill it under a lock") { Advisory = true }];
    }

    private static ImmutableArray<RuleHit> ReplaceGap(SyntaxNode node, RuleContext context)
    {
        if (node is not ExpressionStatementSyntax statement || TableCall.Parse(statement, "Add") is not { Arguments.Count: 2 } add)
            return [];

        if (TableCall.Parse(ValueShapes.Previous(statement), "Remove") is not { } remove || !add.IsSameEntry(remove))
            return [];

        if (context.Model is not null && !(IsUnguarded(add.Table, context) && RuleGuards.IsOrDerivesFrom(context.TypeOf(add.Table), "System.Collections.Generic.IDictionary`2")))
            return [];

        var table = RuleGuards.Shown(add.Table);
        var key = RuleGuards.Shown(add.Key);

        return [new("readers of " + table + " miss " + key + " between Remove and Add", table + "[" + key + "] = " + RuleGuards.Shown(add.Arguments[1])) { Advisory = true }];
    }

    private static bool IsNullableValue(ISymbol? symbol) => symbol is IFieldSymbol { Type.OriginalDefinition.SpecialType: SpecialType.System_Nullable_T };

    private static bool IsUnguarded(ExpressionSyntax target, RuleContext context) =>
        context.SymbolOf(target) is IFieldSymbol { IsStatic: true } field
        && !field.GetAttributes().Any(static attribute => attribute.AttributeClass?.Name is nameof(ThreadStaticAttribute))
        && !IsSerialized(target);

    private static bool IsSerialized(ExpressionSyntax target) =>
        ValueShapes.MemberOf(target) is ConstructorDeclarationSyntax
        || target.Ancestors().Any(static ancestor => ancestor is LockStatementSyntax)
        || ValueShapes.MemberOf(target).DescendantNodes().OfType<InvocationExpressionSyntax>().Any(static call => ValueShapes.CalledName(call) is "Enter" or "TryEnter" or "EnterScope" or "Wait" or "WaitAsync" or "WaitOne");
}
