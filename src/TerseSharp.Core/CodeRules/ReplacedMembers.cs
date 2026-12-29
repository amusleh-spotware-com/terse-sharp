using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ReplacedMembers
{
    private const string ProcessType = "System.Diagnostics.Process";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ModernApi, [SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression], Unseeded),
        new(PolicyRule.ModernApi, [SyntaxKind.SimpleMemberAccessExpression], Ticks),
        new(PolicyRule.ModernApi, [SyntaxKind.InvocationExpression], Looked),
    ];

    private static ImmutableArray<RuleHit> Unseeded(SyntaxNode node, RuleContext context)
    {
        if (node is not BaseObjectCreationExpressionSyntax { ArgumentList.Arguments.Count: 0 } created || WrittenType(created) is not { } type)
            return [];

        if (!ExceptionSyntax.Names(type, "System.Random", context))
            return [];

        return context.Model is null || context.Resolves("System.Random", "Shared")
            ? [new("creates a Random of its own", "Random.Shared")]
            : [];
    }

    private static TypeSyntax? WrittenType(BaseObjectCreationExpressionSyntax created) => created switch
    {
        ObjectCreationExpressionSyntax named => named.Type,
        { Parent: EqualsValueClauseSyntax { Parent.Parent: VariableDeclarationSyntax declared } } => declared.Type,
        _ => null,
    };

    private static ImmutableArray<RuleHit> Ticks(SyntaxNode node, RuleContext context)
    {
        if (node is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "TickCount", Parent: not ArgumentSyntax } access || access.Ancestors().Any(ExpectsWrap))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return RuleGuards.IsNamed(context.SymbolOf(access)?.ContainingType, "System.Environment") && context.Resolves("System.Environment", "TickCount64")
            ? [new("Environment.TickCount turns negative after 24.9 days", "Environment.TickCount64, kept in a long")]
            : [];
    }

    private static bool ExpectsWrap(SyntaxNode ancestor) =>
        ancestor is CastExpressionSyntax { Type: PredefinedTypeSyntax { Keyword.ValueText: "uint" } }
        || ancestor.Kind() is SyntaxKind.UncheckedExpression or SyntaxKind.UncheckedStatement or SyntaxKind.BitwiseAndExpression;

    private static ImmutableArray<RuleHit> Looked(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "GetProcessById" } access, ArgumentList.Arguments: [var id] } call)
            return [];

        if (!ExpectsMiss(call, context))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return RuleGuards.IsNamed(context.SymbolOf(call)?.ContainingType, ProcessType) && context.Resolves(ProcessType, "TryGetProcessById")
            ? [new(RuleGuards.Shown(call) + " throws for a process that is gone, and this try expects that", RuleGuards.Shown(access.Expression) + ".TryGetProcessById(" + RuleGuards.Shown(id) + ", out var process)")]
            : [];
    }

    private static bool ExpectsMiss(InvocationExpressionSyntax call, RuleContext context) =>
        ExceptionSyntax.Guarding(call).FirstOrDefault() is { } guard
        && guard.Catches.Any(clause => Ignores(clause) && CatchesMiss(clause, guard, context));

    private static bool Ignores(CatchClauseSyntax clause) =>
        clause.Filter is null && !CaughtValue.MayRethrow(clause) && !CaughtValue.IsRead(clause);

    private static bool CatchesMiss(CatchClauseSyntax clause, TryStatementSyntax guard, RuleContext context) =>
        ExceptionSyntax.CatchesAll(clause, context)
            ? ExceptionSyntax.Within(guard.Block).OfType<InvocationExpressionSyntax>().Count() is 1
            : clause.Declaration is { } declared && ExceptionSyntax.Names(declared.Type, "System.ArgumentException", context);
}
