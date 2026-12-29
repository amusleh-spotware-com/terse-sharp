using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class KeptStatics
{
    private static readonly FrozenSet<string> Collections = FrozenSet.Create(
        StringComparer.Ordinal, "List", "Queue", "Stack", "ConcurrentBag", "ConcurrentQueue", "ConcurrentStack");

    private static readonly FrozenSet<string> Growing = FrozenSet.Create(
        StringComparer.Ordinal, "Add", "AddRange", "Insert", "Enqueue", "Push");

    private static readonly FrozenSet<string> Bounding = FrozenSet.Create(
        StringComparer.Ordinal, "Remove", "RemoveAll", "RemoveAt", "RemoveRange", "RemoveWhere", "TryRemove", "Clear", "TryTake", "Dequeue", "TryDequeue", "Pop", "TryPop", "Count", "IsEmpty");

    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.KeptAlive, [SyntaxKind.FieldDeclaration], Declared)];

    private static ImmutableArray<RuleHit> Declared(SyntaxNode node, RuleContext context)
    {
        if (node is not FieldDeclarationSyntax { Declaration: { Type: var type, Variables: [var variable, ..] } } field || !field.Modifiers.Any(SyntaxKind.StaticKeyword) || !IsCandidate(type))
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        if (IsDbContext(context.TypeOf(type)))
            return [new("keeps the DbContext " + variable.Identifier + " in a static field", "create one per operation with IDbContextFactory<" + type + ">, or inject a scoped " + type) { At = variable }];

        return type is GenericNameSyntax && IsUnbounded(field, variable, context)
            ? [new("the static " + variable.Identifier + " only ever grows", "remove entries when they end, or cap its size") { At = variable, Advisory = true }]
            : [];
    }

    private static bool IsCandidate(TypeSyntax type) => LifetimeScope.TypeName(type) is { Length: > 0 } name && (type is not GenericNameSyntax || Collections.Contains(name));

    private static bool IsDbContext(ITypeSymbol? type) =>
        RuleGuards.IsOrDerivesFrom(type, "Microsoft.EntityFrameworkCore.DbContext") || RuleGuards.IsOrDerivesFrom(type, "System.Data.Entity.DbContext");

    private static bool IsUnbounded(FieldDeclarationSyntax field, VariableDeclaratorSyntax variable, RuleContext context) =>
        LifetimeScope.IsPrivate(field)
        && LifetimeScope.Owner(field) is { } owner
        && IsOnlyAddedTo(LifetimeField.Reading(variable, owner, context).Uses);

    private static bool IsOnlyAddedTo(ImmutableArray<IdentifierNameSyntax> uses) => uses.All(StaysInside) && uses.Any(IsGrowth);

    private static bool StaysInside(IdentifierNameSyntax use)
    {
        var whole = LifetimeScope.Whole(use);

        return LifetimeUses.Member(whole) is { } member
            ? !Bounding.Contains(member.Identifier.ValueText)
            : whole.Parent is ElementAccessExpressionSyntax or CommonForEachStatementSyntax or LockStatementSyntax;
    }

    private static bool IsGrowth(IdentifierNameSyntax use) => LifetimeScope.Function(use) switch
    {
        null => false,
        ConstructorDeclarationSyntax constructor when constructor.Modifiers.Any(SyntaxKind.StaticKeyword) => false,
        _ => LifetimeUses.Member(LifetimeScope.Whole(use)) is { } member && Growing.Contains(member.Identifier.ValueText),
    };
}
