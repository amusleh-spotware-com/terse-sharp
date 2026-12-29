using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LostTimers
{
    public static ImmutableArray<CodeRule> Rules { get; } =
        [new(PolicyRule.LifetimeAndLocks, [SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression], Created)];

    private static ImmutableArray<RuleHit> Created(SyntaxNode node, RuleContext context)
    {
        if (node is not BaseObjectCreationExpressionSyntax { ArgumentList.Arguments.Count: > 1 } created || !LifetimeScope.MayCreate(created, "Timer") || Lost(created) is not { } measured)
            return [];

        if (context.Model is not null && !RuleGuards.IsNamed(context.TypeOf(created), "System.Threading.Timer"))
            return [];

        return [new(measured, "keep it in a field and dispose it with its owner: _timer = " + RuleGuards.Shown(created))];
    }

    private static string? Lost(BaseObjectCreationExpressionSyntax created) => LifetimeFates.FateOf(created) switch
    {
        CreatedFate.Dropped => "drops the Timer it creates, so the collector stops it",
        CreatedFate.Local when LifetimeScope.Function(created) is not null => Unused(created),
        _ => null,
    };

    private static string? Unused(BaseObjectCreationExpressionSyntax created) =>
        LifetimeLocal.Holding(created) is { } local && !local.References.Any()
            ? "never uses the Timer " + local.Name + " again, so the collector stops it"
            : null;
}
