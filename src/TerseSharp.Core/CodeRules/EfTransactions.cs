using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class EfTransactions
{
    private static readonly FrozenSet<string> Harmless = FrozenSet.Create(
        StringComparer.Ordinal,
        "Dispose", "DisposeAsync", "ConfigureAwait", "Rollback", "RollbackAsync", "CreateSavepoint", "CreateSavepointAsync", "RollbackToSavepoint", "RollbackToSavepointAsync", "TransactionId");

    private static readonly ImmutableArray<string> Writes = ["SaveChanges", "ExecuteSql", "ExecuteUpdate", "ExecuteDelete"];

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.EfCore, [SyntaxKind.InvocationExpression], Unfinished),
    ];

    private static ImmutableArray<RuleHit> Unfinished(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || CallSyntax.NameOf(call.Expression) is not ("BeginTransaction" or "BeginTransactionAsync") || KeptIn(call) is not { } local)
            return [];

        if (context.IsTest || !LosesWrites(ValueShapes.MemberOf(call), local.Identifier.ValueText))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return RuleGuards.IsOrDerivesFrom((context.DeclaredBy(local) as ILocalSymbol)?.Type, "Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction")
            ? [new(local.Identifier.ValueText + " is never committed, so the writes of this method are rolled back when it is disposed", "after the last write: " + Committed(call, local))]
            : [];
    }

    private static VariableDeclaratorSyntax? KeptIn(InvocationExpressionSyntax call)
    {
        SyntaxNode value = call;

        while (value.Parent is AwaitExpressionSyntax or ParenthesizedExpressionSyntax or MemberAccessExpressionSyntax or InvocationExpressionSyntax)
            value = value.Parent;

        return value.Parent is EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax local } ? local : null;
    }

    private static bool LosesWrites(SyntaxNode scope, string local)
    {
        var names = scope.DescendantNodes().OfType<SimpleNameSyntax>().ToArray();

        return names.Any(IsWrite) && !names.Any(IsEnd) && names.Where(name => string.Equals(name.Identifier.ValueText, local, StringComparison.Ordinal)).All(StaysHere);
    }

    private static bool IsWrite(SimpleNameSyntax name) =>
        Writes.Any(write => name.Identifier.ValueText.StartsWith(write, StringComparison.Ordinal));

    private static bool IsEnd(SimpleNameSyntax name) =>
        name.Identifier.ValueText.Contains("Commit", StringComparison.Ordinal) || IsChosenRollback(name);

    private static bool IsChosenRollback(SimpleNameSyntax name) =>
        name.Identifier.ValueText is "Rollback" or "RollbackAsync" && name.FirstAncestorOrSelf<CatchClauseSyntax>() is null;

    private static bool StaysHere(SimpleNameSyntax name) => name.Parent switch
    {
        MemberAccessExpressionSyntax access when access.Expression == name => Harmless.Contains(access.Name.Identifier.ValueText),
        MemberAccessExpressionSyntax or UsingStatementSyntax => true,
        _ => false,
    };

    private static string Committed(InvocationExpressionSyntax call, VariableDeclaratorSyntax local) => CallSyntax.NameOf(call.Expression) is "BeginTransaction"
        ? local.Identifier.ValueText + ".Commit()"
        : "await " + local.Identifier.ValueText + ".CommitAsync()";
}
