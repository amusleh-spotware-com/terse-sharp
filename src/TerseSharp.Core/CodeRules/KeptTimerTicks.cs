using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class KeptTimerTicks
{
    public static bool IsTicking(ITypeSymbol? type, LifetimeField field, RuleContext context) =>
        type is INamedTypeSymbol named && !field.Uses.Any(IsPaused) && Ticks(RuleGuards.FullName(named), field, context);

    private static bool Ticks(string type, LifetimeField field, RuleContext context) => type switch
    {
        "System.Threading.Timer" => field.Values.Any(value => IsPeriodic(value, context)),
        "System.Timers.Timer" => field.Uses.Any(use => IsHandled(use, context)),
        "System.Threading.PeriodicTimer" => field.Uses.Any(IsAwaitedWithoutToken),
        _ => false,
    };

    private static bool IsPeriodic(ExpressionSyntax value, RuleContext context) =>
        value is BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: [var callback, _, _, var period] }
        && !IsOnce(period.ToString())
        && LifetimeHandlers.KeepsOwner(callback.Expression, context);

    private static bool IsOnce(string period) => period is "-1" || period.Contains("Infinite", StringComparison.Ordinal);

    private static bool IsHandled(IdentifierNameSyntax use, RuleContext context) =>
        LifetimeScope.Whole(use).Parent is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Elapsed", Parent: AssignmentExpressionSyntax added }
        && LifetimeHandlers.KeepsOwner(added.Right, context);

    private static bool IsAwaitedWithoutToken(IdentifierNameSyntax use) =>
        LifetimeUses.Member(LifetimeScope.Whole(use)) is { Identifier.ValueText: "WaitForNextTickAsync", Parent.Parent: InvocationExpressionSyntax { ArgumentList.Arguments.Count: 0 } };

    private static bool IsPaused(IdentifierNameSyntax use) => LifetimeUses.Member(LifetimeScope.Whole(use)) is { } member
        && (member.Identifier.ValueText is "Change" || member.Parent?.Parent is AssignmentExpressionSyntax { Right.RawKind: (int)SyntaxKind.FalseLiteralExpression });
}
