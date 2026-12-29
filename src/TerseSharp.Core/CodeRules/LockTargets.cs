using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LockTargets
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.LifetimeAndLocks, [SyntaxKind.LockStatement], Locked)];

    private static ImmutableArray<RuleHit> Locked(SyntaxNode node, RuleContext context)
    {
        if (node is not LockStatementSyntax statement)
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        if (RuleGuards.IsNamed(context.TypeOf(statement.Expression), "System.Threading.SemaphoreSlim"))
            return [Semaphore(RuleGuards.Shown(statement.Expression))];

        return Reason(statement.Expression, context) is { } reason ? [new("locks on " + reason, Gate(context))] : [];
    }

    private static RuleHit Semaphore(string gate) => new(
        "locks on the SemaphoreSlim " + gate + ", which Wait and Release ignore",
        gate + ".Wait(); try { ... } finally { " + gate + ".Release(); }");

    private static string? Reason(ExpressionSyntax target, RuleContext context) => target switch
    {
        ThisExpressionSyntax => "this, which any caller can lock too",
        TypeOfExpressionSyntax => RuleGuards.Shown(target) + ", which the whole process can lock",
        BaseObjectCreationExpressionSyntax => "a new object, so no thread ever waits",
        _ when context.TypeOf(target)?.SpecialType is SpecialType.System_String => "the string " + RuleGuards.Shown(target) + ", which interning shares",
        IdentifierNameSyntax local when IsOwnLocal(local, context) => "the local " + local + ", which no other thread sees",
        _ => null,
    };

    private static bool IsOwnLocal(IdentifierNameSyntax target, RuleContext context) =>
        Creation(target, context) is { } created
        && LifetimeLocal.Holding(created) is { IsCaptured: false } local
        && local.References.All(IsLockedOrLookedAt);

    private static BaseObjectCreationExpressionSyntax? Creation(IdentifierNameSyntax target, RuleContext context) =>
        context.SymbolOf(target) is ILocalSymbol { DeclaringSyntaxReferences: [var reference] }
            ? (reference.GetSyntax(context.Token) as VariableDeclaratorSyntax)?.Initializer?.Value as BaseObjectCreationExpressionSyntax
            : null;

    private static bool IsLockedOrLookedAt(IdentifierNameSyntax reference) =>
        LifetimeScope.Whole(reference).Parent is LockStatementSyntax || LifetimeUses.Classify(reference) is not LifetimeUse.Escape;

    private static string Gate(RuleContext context) => context.Compiles(LanguageFeature.LockType)
        ? "lock a private field: private readonly System.Threading.Lock gate = new()"
        : "lock a private field: private readonly object gate = new object()";
}
